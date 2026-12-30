using System;
using System.Linq;
using Virial;
using Virial.Attributes;
using Virial.Runtime;

namespace TanukiBCL.Roles;

// NoS loads Libraries/ before compiling Scripts/. Keep the Windows map
// optional for platforms that do not reference desktop libraries.
[NebulaPreprocess(PreprocessPhase.PostRoles)]
public static class ZeroWard
{
    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
        if (!OperatingSystem.IsWindows()) return;
        var log = NebulaAPI.Logging.NebulaLogger("TanukiZeroWard");
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        if (assemblies.Any(a => a.GetName().Name is "AUMapRuntime" or "ZeroWard.Compat"))
        {
            log.Error("外付けの AUMapRuntime または ZeroWard.Compat が読み込まれたため、第零区の二重登録を防止しました。");
            return;
        }
        var library = assemblies.SingleOrDefault(a => a.GetName().Name == "TanukiBCL.ZeroWard");
        if (library == null)
        {
            log.Error("NoS が Libraries/TanukiBCL.ZeroWard.dll を読み込めませんでした。");
            return;
        }
        var entry = library.GetType("ZeroWard.Compat.WardAddon", throwOnError: true)!;
        var initialize = entry.GetMethod("Initialize", Type.EmptyTypes)
            ?? throw new MissingMethodException(entry.FullName, "Initialize");
        initialize.Invoke(null, null);
        log.Message("Ward Zero initialized from addon Libraries.");
    }
}
