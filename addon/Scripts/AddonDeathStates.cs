using Virial.Attributes;
using Virial.Runtime;
using Virial.Text;

namespace TanukiBCL.Roles;

[NebulaPreprocess(PreprocessPhase.PreRoles)]
public static class AddonDeathStates
{
    public static CommunicableTextTag MegaphoneLaser { get; private set; } = null!;
    public static CommunicableTextTag SuperHero { get; private set; } = null!;
    public static CommunicableTextTag EvilHero { get; private set; } = null!;
    public static CommunicableTextTag Bibiri { get; private set; } = null!;
    public static CommunicableTextTag Talkative { get; private set; } = null!;
    public static CommunicableTextTag LimitSpeech { get; private set; } = null!;
    public static CommunicableTextTag NGWord { get; private set; } = null!;

    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
        // Like PsychoWheelTags, register before roles initialize. Use the public API for kill RPC tags.
        MegaphoneLaser = preprocessor.RegisterCommunicableText("state.tanukiMegaphoneLaser");
        SuperHero = preprocessor.RegisterCommunicableText("state.tanukiSuperHero");
        EvilHero = preprocessor.RegisterCommunicableText("state.tanukiEvilHero");
        Bibiri = preprocessor.RegisterCommunicableText("state.tanukiBibiri");
        Talkative = preprocessor.RegisterCommunicableText("state.tanukiTalkative");
        LimitSpeech = preprocessor.RegisterCommunicableText("state.tanukiLimitSpeech");
        NGWord = preprocessor.RegisterCommunicableText("state.tanukiNGWord");
    }
}
