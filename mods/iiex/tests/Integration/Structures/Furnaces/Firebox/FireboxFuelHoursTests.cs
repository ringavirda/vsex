using System.Linq;
using System.Text;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Crucible;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>How long the firebox says its fuel lasts at the present draught.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FireboxFuelHoursTests {
  private const string CoalCode = "game:ore-bituminouscoal";

  private static BlockEntityPuddlingFurnace Burning(
    bool open = true,
    string fuelCode = "game:coke",
    float heat = 1400f
  ) {
    TestLang.Init();
    var (furnace, _) = FireboxTickTests.LoadedPuddler(fuelCode: fuelCode);
    Assert.True(furnace.Lit);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", heat);
    SetDamper(furnace, open);
    return furnace;
  }

  private static void SetDamper(BlockEntityPuddlingFurnace furnace, bool open) {
    var damper = new BlockEntityPuddlingTop();
    if (open)
      damper.Toggle();
    ReflectionHelpers.SetField(furnace, "<Cap>k__BackingField", damper);
  }

  private static BlockEntityPuddlingFirebox Part(
    BlockEntityPuddlingFurnace furnace
  ) =>
    BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityPuddlingFirebox>(
      furnace.Api.World,
      furnace.FireboxCells[0]
    )!;

  private static int Units(BlockEntityPuddlingFurnace furnace) =>
    Part(furnace).Grate!.Units + Part(furnace).Fireplace!.Units;

  private static void Spend(BlockEntityPuddlingFurnace furnace, float hours) =>
    ReflectionHelpers.Invoke(
      furnace,
      "SpendFuel",
      ReflectionHelpers.Invoke(furnace, "CollectCharge")!,
      hours
    );

  // Fails when the hours miss the fuel's mass, the draught or what is owed already (mutants: the mass factor dropped;
  // the owed debt not taken off).
  [Fact]
  public void The_fuel_burns_out_when_the_hours_are_up() {
    BlockEntityPuddlingFurnace furnace = Burning();
    Spend(furnace, 2f);
    float hours = furnace.FuelHoursLeft();
    Spend(furnace, 1f);
    Assert.Equal(hours - 1f, furnace.FuelHoursLeft(), 2);

    Spend(furnace, hours - 1.05f);
    Assert.Equal(1, Units(furnace));
    Spend(furnace, 0.1f);

    Assert.Equal(0, Units(furnace));
    Assert.Equal(0f, furnace.FuelHoursLeft());
  }

  // Fails when a coal's mass leaves its hours outside the rule: about 1 game hour at the working heat with the damper
  // open, about 3 shut (mutant: FuelItemMassCoalKg back at 287.7).
  [Fact]
  public void A_coal_lasts_about_an_hour_open_and_three_shut() {
    BlockEntityPuddlingFurnace probe = FireboxTickTests.LoadedPuddler().Item1;
    float heat = DraughtSettle.Settles(probe, 11f);

    BlockEntityPuddlingFurnace open = Burning(true, CoalCode, heat);
    float openHours = open.FuelHoursLeft() / Units(open);
    BlockEntityPuddlingFurnace shut = Burning(false, CoalCode, heat);
    float shutHours = shut.FuelHoursLeft() / Units(shut);

    Assert.InRange(openHours, 0.9f, 1.1f);
    Assert.InRange(shutHours, 2.6f, 3.2f);
  }

  // Fails when the hours ignore the damper (mutant: damperOpen passed true in FuelHoursLeft).
  [Fact]
  public void A_shut_damper_makes_the_fuel_last_longer() {
    BlockEntityPuddlingFurnace furnace = Burning();
    float open = furnace.FuelHoursLeft();

    SetDamper(furnace, open: false);

    Assert.Equal(
      open / IiexValues.StackDamperShutFactor,
      furnace.FuelHoursLeft(),
      1
    );
  }

  // Fails when the puddling firebox leaves the line out or prints it over a dead fire (mutants: AppendFuelHours dropped
  // from BlockEntityPuddlingFirebox.GetBlockInfo; the Lit guard dropped).
  [Fact]
  public void The_puddling_firebox_tells_the_hours_while_it_burns() {
    BlockEntityPuddlingFurnace furnace = Burning();
    BlockEntityPuddlingFirebox part = Part(furnace);
    Assert.Contains("firebox-fuel-hours", Info(part));

    FireboxTickTests.PutFlag(furnace, false);

    Assert.DoesNotContain("firebox-fuel-hours", Info(part));
  }

  // Fails when a loose firebox under a furnace leaves the line out (mutant: AppendFuelHours dropped from
  // BlockEntityFirebox.GetBlockInfo).
  [Fact]
  public void The_heating_firebox_tells_the_hours() {
    TestLang.Init();
    var furnace = new BlockEntityHeatingFurnace();
    StructureRig rig = FurnaceLayoutRig.Stand(
      furnace,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-heatingcore-tier1",
      "north"
    );
    FurnaceLayoutRig.LoadFireboxes(
      rig,
      furnace,
      FuelBedText.DefaultCellCapacity
    );
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1400f);

    Assert.Contains(
      "firebox-fuel-hours",
      Info(rig.World.GetBlockEntity(furnace.FireboxCells[0])!)
    );
  }

  // Fails when the crucible hearth leaves the line out (mutant: AppendFuelHours dropped from BlockEntityFirebox.GetBlockInfo)
  // or tells it twice (mutant: the call repeated in BlockEntityCrucibleHearth.GetBlockInfo).
  [Fact]
  public void The_crucible_hearth_tells_the_hours() {
    TestLang.Init();
    var furnace = new BlockEntityCrucibleFurnace();
    StructureRig rig = FurnaceLayoutRig.Stand(
      furnace,
      BlockCrucibleFurnaceCore.Definitions("iiex").Single(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-cruciblecore-tier1",
      "north"
    );
    FurnaceLayoutRig.SeatCrucibleHearth(
      rig,
      furnace,
      FuelBedText.DefaultCellCapacity
    );
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1400f);

    string info = Info(rig.World.GetBlockEntity(furnace.FireboxCells[0])!);

    Assert.Equal(1, info.Split("firebox-fuel-hours").Length - 1);
  }

  private static string Info(BlockEntity part) {
    var sb = new StringBuilder();
    part.GetBlockInfo(null!, sb);
    return sb.ToString();
  }
}
