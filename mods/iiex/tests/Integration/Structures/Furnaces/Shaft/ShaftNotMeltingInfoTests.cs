using System.Linq;
using System.Text;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using NSubstitute;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a shaft furnace's hearth says while it fires over the melt line and melts nothing.</summary>
public class ShaftNotMeltingInfoTests {
  private const string Coke = "game:coke";
  private const string Pig = "iiex:metalchunk-pigiron";

  private static ChargeColumn ColumnOf(CupolaRig rig) =>
    rig.Furnace.ShaftColumns.Values.Single();

  // A blown-in cupola over `layers`, bottom first, held at 1500 C after two ticks.
  private static CupolaRig Lit(
    params (string Code, int Units, float Temp)[] layers
  ) {
    TestLang.Init();
    var rig = new CupolaRig(charge: -1);
    foreach (var (code, units, temp) in layers)
      ColumnOf(rig).Push(code, units, temp, default);
    rig.FeedBlast().BlowIn().Tick(2).SetTemp(1500f);
    rig.World.World.ElapsedMilliseconds.Returns(10000L);
    return rig;
  }

  private static string Hearth(CupolaRig rig) {
    var sb = new StringBuilder();
    rig.Furnace.GetBlockInfo(rig.World.Player().Player, sb);
    return sb.ToString();
  }

  // Fails when the shaft shows the core's countdown (mutant: the shaft's ShowsMeltProgress override returns true), or
  // the empty slice goes unnamed (mutant: AppendNotMeltingInfo's line not appended).
  [Fact]
  public void A_cupola_with_coke_alone_in_its_slice_names_no_metal_and_no_countdown() {
    CupolaRig rig = Lit((Coke, 3000, 20f));
    Assert.Equal(FurnaceState.Firing, rig.State);

    string info = Hearth(rig);

    Assert.DoesNotContain("bf-info-meltingin", info);
    Assert.Contains(IiexLang.CupolaInfoNometal, info);
    Assert.DoesNotContain(IiexLang.CupolaInfoBeddeep, info);
  }

  // Fails when metal over the slice reads as none charged (mutant: `above` never set in AppendNotMeltingInfo), or the
  // cupola reads it in the blast furnace's words (mutant: the cupola's BurdenAboveZoneKey override removed).
  [Fact]
  public void A_cupola_with_metal_over_a_deep_bed_names_the_bed_burning_down() {
    CupolaRig rig = Lit((Coke, 4000, 20f), (Pig, 750, 20f));
    Assert.Equal(FurnaceState.Firing, rig.State);

    string info = Hearth(rig);

    Assert.Contains(IiexLang.CupolaInfoBeddeep, info);
    Assert.DoesNotContain(IiexLang.CupolaInfoNometal, info);
    Assert.DoesNotContain(IiexLang.BfInfoBurdenabove, info);
  }

  // Fails when a zone holding metal is still called empty (mutant: the `return` on a zone's burden out of
  // AppendNotMeltingInfo).
  [Fact]
  public void A_cupola_with_cold_metal_in_its_slice_names_no_empty_slice() {
    CupolaRig rig = Lit((Coke, 2000, 20f), (Pig, 750, 20f));

    string info = Hearth(rig);

    Assert.DoesNotContain(IiexLang.CupolaInfoNometal, info);
    Assert.DoesNotContain(IiexLang.CupolaInfoBeddeep, info);
  }

  // A blown-in cold blast furnace whose columns hold `layers`, bottom first, each in its charging round, held at
  // 1700 C after two ticks.
  private static string ColdBlastHearth(
    params (string Code, int Units, int Round)[] layers
  ) {
    TestLang.Init();
    var rig = new ColdBlastFurnaceRig(charge: -1).PressuriseBlast();
    foreach (ChargeColumn column in rig.Core.ShaftColumns.Values)
      foreach (var (code, units, round) in layers)
        column.Push(code, units, 20f, default, round);
    rig.BlowIn().RunLive(2);
    ReflectionHelpers.SetProperty(rig.Core, "_internalTemp", 1700f);
    Assert.Equal(FurnaceState.Firing, rig.Core.State);
    rig.World.World.ElapsedMilliseconds.Returns(10000L);
    var sb = new StringBuilder();
    rig.Core.GetBlockInfo(rig.World.Player().Player, sb);
    return sb.ToString();
  }

  // Fails when the cold blast hearth reads the cupola's words or none (mutant: NoBurdenInZoneKey returns the cupola's
  // key) or shows the countdown (mutant: ShowsMeltProgress true).
  [Fact]
  public void A_cold_blast_furnace_with_coke_alone_names_no_burden() {
    string info = ColdBlastHearth((Coke, 320, 0));

    Assert.Contains(IiexLang.BfInfoNoburden, info);
    Assert.DoesNotContain(IiexLang.BfInfoBurdenabove, info);
    Assert.DoesNotContain("bf-info-meltingin", info);
  }

  // Fails when burden over a zone of coke alone reads as none charged (mutant: `above` never set in
  // AppendNotMeltingInfo) or as the empty zone's line (mutant: the shaft's BurdenAboveZoneKey returns BfInfoNoburden).
  [Fact]
  public void A_cold_blast_furnace_with_burden_over_a_coke_zone_names_it_above() {
    string info = ColdBlastHearth(
      (Coke, 320, 0),
      (Coke, 160, 1),
      ("iiex:burden", 160, 1)
    );

    Assert.Contains(IiexLang.BfInfoBurdenabove, info);
    Assert.DoesNotContain(IiexLang.BfInfoNoburden, info);
  }
}
