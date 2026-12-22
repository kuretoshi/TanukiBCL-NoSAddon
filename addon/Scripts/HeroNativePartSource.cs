using System;
using System.Collections.Generic;
using Nebula.Modules;
using Nebula.Modules.Cosmetics;

namespace TanukiBCL.Roles;

// All source items are ordinary MoreCosmic definitions. NoS has Hat and Visor
// addon items; a full-body "skin" is a Hat, as with other NoS full-body outfits.
internal static class HeroNativePartSource
{
    internal sealed class Source
    {
        internal HeroCostumeSlot Slot;
        internal string Pose = "", Directory = "";
        internal CosmicImage Image = null!;
    }
    internal static IEnumerable<Source> For(HeroKind kind)
    {
        foreach (var slot in new[] { HeroCostumeSlot.Skin, HeroCostumeSlot.Hat, HeroCostumeSlot.Visor })
        {
            string name = "TanukiBCL_" + (kind == HeroKind.Super ? "Super" : "Evil") + "Hero" + slot;
            string directory = slot == HeroCostumeSlot.Visor ? "visors" : "hats";
            if (slot == HeroCostumeSlot.Visor)
            {
                if (!MoreCosmic.AllVisors.TryGetValue(CosmicVisor.IdToProductId(name),out var item) ||
                    !MoreCosmic.AllVisors.TryGetValue(CosmicVisor.IdToProductId(name+"Zipline"),out var zip))
                    throw new InvalidOperationException("NoS hero visor definition is not loaded: " + name);
                foreach (var source in Images(slot,directory,item.Main,item.Move,item.Climb,item.ClimbDown,item.EnterVent,zip.Main)) yield return source;
            }
            else
            {
                if (!MoreCosmic.AllHats.TryGetValue(CosmicHat.IdToProductId(name),out var item) ||
                    !MoreCosmic.AllHats.TryGetValue(CosmicHat.IdToProductId(name+"Zipline"),out var zip))
                    throw new InvalidOperationException("NoS hero hat definition is not loaded: " + name);
                foreach (var source in Images(slot,directory,item.Main,item.Move,item.Climb,item.ClimbDown,item.EnterVent,zip.Main)) yield return source;
            }
        }
    }
    private static IEnumerable<Source> Images(HeroCostumeSlot slot, string directory, params CosmicImage?[] images)
    {
        var names = new[] { "Main", "Move", "Climb", "ClimbDown", "EnterVent", "Zipline" };
        for (int i = 0; i < images.Length; i++) if (images[i] is CosmicImage image)
            yield return new Source { Slot = slot, Directory = directory, Pose = names[i], Image = image };
    }
    internal static System.IO.Stream Open(Source source) => NebulaAddon.GetAddon("tanuki.bcl.roles")?.OpenStream("MoreCosmic/"+source.Directory+"/"+source.Image.Address)
        ?? throw new InvalidOperationException("NoS hero image missing: " + source.Image.Address);
}
