namespace TanukiBCL.Roles;

public static class VoicePlatform
{
    // Starlight users use Android/Web BCL. They do not run a desktop BCL
    // process beside the game, or share its local descriptor directory.
    public static bool UsesDesktopBridge =>
#if ANDROID
        false;
#else
        true;
#endif
}
