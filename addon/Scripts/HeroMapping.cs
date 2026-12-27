using System.Collections.Generic;
using Nebula;
using Nebula.Utilities;
using UnityEngine;
using Virial;
using Virial.Game;

namespace TanukiBCL.Roles;

// One local overlay per match. Only the perk use is synchronized. No extra
// position messages are needed for the players already tracked by NoS.
internal sealed class HeroMapping
{
    private static readonly WrapSpriteLoader Pin = VoiceRoleIcons.Cached("HeroHud/MappingPin.png", .24f);
    private readonly List<SpriteRenderer> markers = new();
    private GameObject? layer;
    internal bool TaskMapOpen { get; set; }

    internal void Update(Game game, bool active)
    {
        if (!active)
        {
            if (layer != null) Close();
            return;
        }
        var map = MapBehaviour.Instance;
        if (!TaskMapOpen || map == null || !map.IsOpen)
        {
            if (layer != null && layer.activeSelf) layer.SetActive(false);
            return;
        }
        if (layer == null || layer.transform.parent != map.transform)
        {
            Close();
            layer = UnityHelper.CreateObject("TanukiHeroMapping", map.transform, new(0, 0, -2f));
        }
        var team = HeroMode.KindOf(game.LocalPlayer);
        byte mapId = NebulaAPI.AmongUs.MapId;
        var center = VanillaAsset.GetMapCenter(mapId);
        float scale = VanillaAsset.GetMapScale(mapId);
        int count = 0;
        foreach (var player in game.GetAllPlayers())
        {
            if (!HeroModeRules.MappedEnemy(team, HeroMode.KindOf(player), player.IsDead, player.IsDisconnected)) continue;
            if (count == markers.Count)
            {
                var pin = UnityHelper.CreateObject<SpriteRenderer>("Enemy", layer.transform, new(0, 0, 0));
                pin.sortingOrder = 15;
                markers.Add(pin);
            }
            var marker = markers[count++];
            if (!VoiceRoleIcons.IsAlive(marker.sprite)) marker.sprite = Pin.GetSprite();
            var pos = VanillaAsset.ConvertToMinimapPos(player.Position, center, scale);
            // Anchor the tip, keeping the pin above the exact player position.
            marker.transform.localPosition = new Vector3(pos.x, pos.y + .13f, 0);
            if (!marker.enabled) marker.enabled = true;
        }
        for (int i = count; i < markers.Count; i++) markers[i].enabled = false;
        if (!layer.activeSelf) layer.SetActive(true);
    }

    internal void Close()
    {
        if (layer != null)
        {
            layer.SetActive(false);
            Object.Destroy(layer);
            layer = null;
        }
        markers.Clear();
    }
}
