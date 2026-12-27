using System.Collections.Generic;
using Nebula.Map;
using Virial;

namespace TanukiBCL.Roles;

internal sealed class NGWordSabotage
{
    private readonly Dictionary<NGReward, SystemTypes> systems = new();
    private readonly NGSabotageRound round = new();
    private SabotageSystemType? sabotage;
    private float retryAt;

    private static ISystemType? SystemOnShip(SystemTypes type) =>
        ShipStatus.Instance.Systems.TryGetValue(type, out var system) ? system : null;

    internal NGReward[] LoadMap(bool burger)
    {
        sabotage = SystemOnShip(SystemTypes.Sabotage)?.TryCast<SabotageSystemType>();
        if (sabotage != null)
        {
            // NoS leaves the mirrored Skeld's map-data slot empty.
            var map = MapData.GetCurrentMapData() ?? MapData.GetMapData(0);
            foreach (var type in map.GetSabotageSystemTypes())
            {
                var system = SystemOnShip(type);
                if (type is SystemTypes.Reactor or SystemTypes.Laboratory or SystemTypes.HeliSabotage &&
                    system?.TryCast<ICriticalSabotage>() != null) systems[NGReward.Reactor] = type;
                if (type == SystemTypes.Comms && system?.TryCast<IActivatable>() != null) systems[NGReward.Comms] = type;
                if (type == SystemTypes.LifeSupp && system?.TryCast<LifeSuppSystemType>() != null) systems[NGReward.Oxygen] = type;
            }
        }
        return NGWordModeRules.Buttons(systems.ContainsKey(NGReward.Reactor), systems.ContainsKey(NGReward.Comms),
            systems.ContainsKey(NGReward.Oxygen), burger);
    }

    // Both single-panel and paired-panel comms implement IActivatable.
    internal bool CommsActive => SystemOnShip(SystemTypes.Comms)?.TryCast<IActivatable>()?.IsActive == true;

    internal bool CanCall(NGReward kind) => systems.ContainsKey(kind) && sabotage != null &&
        round.CanReserve(sabotage.AnyActive);

    // There are no impostors in this mode. The host starts the real repair
    // system directly, without changing the ordinary sabotage cooldown.
    private bool Start(NGReward kind)
    {
        if (sabotage == null || sabotage.AnyActive || !systems.TryGetValue(kind, out var type)) return false;
        byte signal = type switch
        {
            SystemTypes.LifeSupp => LifeSuppSystemType.StartCountdown,
            SystemTypes.Comms => HudOverrideSystemType.DamageBit,
            SystemTypes.HeliSabotage => (byte)HeliSabotageSystem.Tags.DamageBit,
            _ => ReactorSystemType.StartCountdown
        };
        ShipStatus.Instance.RpcUpdateSystem(type, signal);
        return SystemOnShip(type)?.TryCast<IActivatable>()?.IsActive == true;
    }

    internal bool Prepare(byte owner, NGReward kind, int task, bool meeting)
    {
        // Claim the shared slot before the system update or perk RPC can
        // dispatch another request. Rejected requests spend no charges.
        if (!CanCall(kind) || !round.Reserve(owner, kind, task, meeting)) return false;
        if (meeting || Start(kind)) return true;
        round.Release(owner, task);
        return false;
    }

    internal void Track(byte owner, NGReward kind, int task, bool queued)
    {
        if (!AmongUsClient.Instance.AmHost) round.Reserve(owner, kind, task, queued);
        retryAt = 0f;
        if (queued) NGWordMode.Current?.Notify(NGWordPerks.Text("queued"));
    }

    internal void Release(byte owner, int task) => round.Release(owner, task);

    // Read the ship's own clock on each client. Queued and untimed sabotages have no timer.
    internal (NGReward kind, int seconds) Countdown
    {
        get
        {
            if (round.Queued || round.Kind is not NGReward kind || kind == NGReward.Comms ||
                !systems.TryGetValue(kind, out var type)) return default;
            var system = SystemOnShip(type);
            if (system?.TryCast<IActivatable>()?.IsActive != true) return default;
            float remaining = system.TryCast<LifeSuppSystemType>()?.Countdown ?? system.TryCast<ICriticalSabotage>()?.Countdown ?? 0f;
            return (kind, UnityEngine.Mathf.CeilToInt(remaining));
        }
    }

    internal byte? Update(bool inMeeting)
    {
        if (round.Kind is not NGReward kind || !systems.TryGetValue(kind, out var type)) return null;
        bool host = AmongUsClient.Instance.AmHost;
        if (!host && !round.Queued) return null;
        var system = SystemOnShip(type);
        bool active = system?.TryCast<IActivatable>()?.IsActive == true;
        if (round.Queued)
        {
            if (inMeeting || HeroSpeechHost.IsPresent(ExileController.Instance)) return null;
            if (!active && host)
            {
                if (UnityEngine.Time.unscaledTime < retryAt) return null;
                retryAt = UnityEngine.Time.unscaledTime + 1f;
                if (!Start(kind)) return null;
            }
            round.Started();
            return null;
        }
        var oxygen = system?.TryCast<LifeSuppSystemType>();
        var critical = system?.TryCast<ICriticalSabotage>();
        float countdown = oxygen?.Countdown ?? critical?.Countdown ?? float.PositiveInfinity;
        var winner = round.Observe(active, countdown);
        if (round.Kind != null) return null;
        NGWordPerks.EndSabotage(round.Owner, round.Task);
        if (winner == null) return null;
        // Match the native cleanup, even if the caller has since disconnected.
        if (oxygen != null) oxygen.Countdown = LifeSuppSystemType.CountdownStopped;
        else critical?.ClearSabotage();
        return winner;
    }
}
