using Nebula.Roles.Crewmate;
using Nebula.Roles.Impostor;
using Virial;
using Virial.Assignable;
using Virial.Game;

namespace TanukiBCL.Roles;

// RoleTask enables the real task consoles even on the impostor side, without
// adding either team's endless assignments to the crewmate victory quota.
internal sealed class HeroTaskRole : RuntimeSingleAbilityAssignable<HeroAbility>, RuntimeRole
{
    internal HeroTaskRole(Player player, DefinedSingleAbilityRole<HeroAbility> role, int[] arguments)
        : base(player, role, arguments) { }
    RoleTaskType RuntimeRole.TaskType => RoleTaskType.RoleTask;
}

public sealed class SuperHero : DefinedSingleAbilityRoleTemplate<HeroAbility>, DefinedRole, IAnimatedRoleDocument
{
    private static readonly HeroRoleSettings Options = new("tanukiSuperHero");
    public static readonly SuperHero MyRole = new();
    private SuperHero() : base("tanukiSuperHero", new Virial.Color(70, 180, 245), RoleCategory.CrewmateRole, Crewmate.MyTeam, Options.All)
    {
        HeroAbility.EnsureRpcRegistered();
        ConfigurationHolder!.Illustration = HeroVisual.SuperIcon;
        ConfigurationHolder.AddTags(AddonRoleTag.Tag);
    }
    Virial.Media.Image? DefinedAssignable.IconImage => HeroVisual.SuperIcon;
    void IAnimatedRoleDocument.DrawGuide(RoleGuide guide) => guide.Hero(false);
    public override HeroAbility CreateAbility(Player player, int[] arguments) => new(player, HeroKind.Super, Options);
    RuntimeRole RuntimeAssignableGenerator<RuntimeRole>.CreateInstance(Player player, int[] arguments) =>
        HeroMode.IsSelected ? new HeroTaskRole(player, this, arguments) : new RuntimeSingleAbilityAssignable<HeroAbility>(player, this, arguments);
    AbilityAssignmentStatus DefinedRole.AssignmentStatus => AbilityAssignmentStatus.CanLoadToCrewmate;
    MultipleAssignmentType DefinedRole.MultipleAssignment => MultipleAssignmentType.AsUniqueKillAbility;
}

public sealed class EvilHero : DefinedSingleAbilityRoleTemplate<HeroAbility>, DefinedRole, IAnimatedRoleDocument
{
    private static readonly HeroRoleSettings Options = new("tanukiEvilHero");
    public static readonly EvilHero MyRole = new();
    private EvilHero() : base("tanukiEvilHero", Virial.Color.ImpostorColor, RoleCategory.ImpostorRole, Impostor.MyTeam, Options.All)
    {
        HeroAbility.EnsureRpcRegistered();
        ConfigurationHolder!.Illustration = HeroVisual.EvilIcon;
        ConfigurationHolder.AddTags(AddonRoleTag.Tag);
    }
    Virial.Media.Image? DefinedAssignable.IconImage => HeroVisual.EvilIcon;
    void IAnimatedRoleDocument.DrawGuide(RoleGuide guide) => guide.Hero(true);
    public override HeroAbility CreateAbility(Player player, int[] arguments) => new(player, HeroKind.Evil, Options);
    RuntimeRole RuntimeAssignableGenerator<RuntimeRole>.CreateInstance(Player player, int[] arguments) =>
        HeroMode.IsSelected ? new HeroTaskRole(player, this, arguments) : new RuntimeSingleAbilityAssignable<HeroAbility>(player, this, arguments);
    AbilityAssignmentStatus DefinedRole.AssignmentStatus => AbilityAssignmentStatus.Killers;
    MultipleAssignmentType DefinedRole.MultipleAssignment => MultipleAssignmentType.AsUniqueKillAbility;
}
