using System;
using UnityEngine;

namespace AUMapRuntime;

// A single lobby shortcut. The upstream freeplay launcher and test controls
// are deliberately outside the library's compile list.
public sealed class Runner : MonoBehaviour
{
    public Runner(IntPtr pointer) : base(pointer) { }

    private void Update()
    {
        VanillaShips.Tick();
        if (LobbyBehaviour.Instance != null && ShipStatus.Instance == null)
        {
            MapSelection.HostTick();
            MapPicker.Tick();
            if (Input.GetKey(KeyCode.LeftShift) && Input.GetKeyDown(KeyCode.M) &&
                HudManager.Instance?.Chat?.IsOpenOrOpening != true) MapPicker.Next();
        }
        if (!MapRegistry.IsActive) return;
        InvestigationDevices.Tick();
        DoorSystems.Tick();
    }

    private void LateUpdate()
    {
        if (!MapRegistry.IsActive) return;
        MotionPlayer.Tick();
        DoorPictures.Tick();
        SceneryLoader.Tick();
    }

    internal static void Notify(string message)
    {
        var hud = HudManager.Instance;
        if (hud != null && hud.Notifier != null) hud.Notifier.AddDisconnectMessage(message);
        Log.LogInfo($"notify: {message}");
    }
}
