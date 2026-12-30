using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TMPro;
using UnityEngine;
using SpriteAsset = UnityEngine.Sprite;

namespace ZeroWard.Compat;

public sealed partial class ZeroWardPlugin
{
    private static class PickerArt
    {
        private static readonly Dictionary<string, Texture2D> textures = new();
        private static readonly Dictionary<(string, Vector2), SpriteAsset> sprites = new();
        private static bool failed;

        internal static void Install()
        {
            Type picker = Runtime("MapPicker");
            static HarmonyMethod Patch(string method) => new(typeof(PickerArt), method);
            Patches.Patch(AccessTools.Method(picker, "Fitted"), prefix: Patch(nameof(Fit)));
            Patches.Patch(AccessTools.Method(picker, "UpdateSprites"), postfix: Patch(nameof(SetNames)));
            Patches.Patch(AccessTools.Method(picker, "Refresh"), postfix: Patch(nameof(ShowName)));
        }

        // Fitted is also called for unselected buttons. The package argument,
        // not the shared custom map ID, identifies the art for each one.
        private static bool Fit(object __0, SpriteAsset __1, ref SpriteAsset __result)
        {
            if (!IsWard(__0) || __1 == null) return true;
            var size = __1.bounds.size;
            // MapImage holds the 844 x 89 panorama in the picker but the
            // 342 x 72 wordmark in the room summary. The button is square.
            string slot = size.x > 7 * size.y ? "Banner" : size.x > 2 * size.y ? "Name" : "Icon";
            var art = Load(slot, size);
            if (art == null) return true;
            __result = art;
            return false;
        }

        // The picker and the room summary have their own tables. AUMapRuntime
        // leaves NameImage empty in both and supplies a TMP label in the picker.
        private static void SetNames(IList ____entries)
        {
            bool ward = IsWardPackage();
            foreach (ITuple row in ____entries)
            {
                var entry = (MapIconByName)row[0];
                var original = (MapIconByName)row[1];
                if (ward && original.NameImage != null)
                    entry.NameImage = Load("Name", original.NameImage.bounds.size);
                else if (IsOurName(entry.NameImage))
                    entry.NameImage = null;
            }
        }

        private static bool IsOurName(SpriteAsset sprite) => sprite != null && sprite.name == "ZeroWard.Name";

        private static void ShowName(GameOptionsMapPicker ____picker, TextMeshPro ____label)
        {
            if (____picker == null || ____picker.selectedMapId != CustomId || ____picker.MapName == null) return;
            foreach (var icon in ____picker.AllMapIcons)
            {
                if ((byte)icon.Name != CustomId) continue;
                if (IsOurName(icon.NameImage))
                {
                    ____picker.MapName.sprite = icon.NameImage;
                    if (____label != null) ____label.gameObject.SetActive(false);
                }
                else if (IsOurName(____picker.MapName.sprite)) ____picker.MapName.sprite = null;
                break;
            }
        }

        private static SpriteAsset Load(string id, Vector2 size)
        {
            if (failed || size.x <= 0 || size.y <= 0) return null;
            if (sprites.TryGetValue((id, size), out var sprite) && sprite != null) return sprite;
            try
            {
                if (!textures.TryGetValue(id, out var texture) || texture == null)
                {
                    using var file = typeof(PickerArt).Assembly.GetManifestResourceStream($"Ward.{id}.png")
                        ?? throw new FileNotFoundException(id);
                    using var reader = new BinaryReader(file);
                    var bytes = reader.ReadBytes(checked((int)file.Length));
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                    if (!ImageConversion.LoadImage(texture, bytes, true))
                    {
                        UnityEngine.Object.Destroy(texture);
                        throw new InvalidDataException(id);
                    }
                    texture.name = $"ZeroWard.{id}";
                    texture.wrapMode = TextureWrapMode.Clamp;
                    texture.filterMode = FilterMode.Trilinear;
                    textures[id] = texture;
                }
                float ppu = Mathf.Max(texture.width / size.x, texture.height / size.y);
                sprite = SpriteAsset.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    new Vector2(.5f, .5f), ppu, 0, SpriteMeshType.FullRect);
                sprite.name = texture.name;
                return sprites[(id, size)] = sprite;
            }
            catch (Exception e)
            {
                failed = true;
                logger.LogWarning($"Falling back to AUMapRuntime lobby art: {e.Message}");
                return null;
            }
        }
    }
}
