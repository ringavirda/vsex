using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola's and the cold blast furnace's block info reads in one order whatever the state: state and
/// temperature with the one thing wrong after them on the same line, the hearth, the taps, the charge, the rate and
/// heat.</summary>
[Collection(LangCollection.Name)]
public class ShaftInfoOrderTests {
  private static readonly (int Group, string Pattern)[] Groups =
  [
    (1, "^(Unlit|Firing, |Melting, |Banked, |Out, cooling: )"),
    (
      2,
      "^(Out: |Exhaust full|Charged: (hold|light)|No coke at|Metal at|Burden at|Going out|The iron pushed|Starved|Blast: none"
        + "|Coke bed too deep|Shaft holds|Too cold to melt|No metal|No burden|Waiting:|First burden|Slag has reached|No canal)"
    ),
    (3, "^(Iron: |Slag: )"),
    (4, "^Taps?: "),
    (5, "^Charged, not yet melted"),
    (6, "^(Making: |Heat: |Under the |Banked: cooling|Iron tap shut)"),
  ];

  private static int GroupOf(string line) =>
    Groups.Single(g => Regex.IsMatch(line, g.Pattern)).Group;

  public static IEnumerable<object[]> Cases() =>
    from cupola in new[] { true, false }
    from state in new[]
    {
      "unlit",
      "lit",
      "melting",
      "flooded",
      "out with metal",
      "banked",
    }
    select new object[] { cupola, state };

  private static ShaftOutTests.Stood Stage(bool cupola, string state) {
    var stood = ShaftOutTests.Stand(cupola);
    var furnace = stood.Furnace;
    if (state == "unlit") {
      ShaftOutTests.Lay(stood, "game:coke", 640);
      return stood;
    }
    ShaftOutTests.Lay(stood, "game:coke", 640);
    ShaftOutTests.Burn(stood);
    if (state is "lit" or "melting") {
      ReflectionHelpers.SetField(furnace, "<BlastFlowLps>k__BackingField", 5f);
      ShaftOutTests.Pool(stood, 4);
    }
    if (state == "lit")
      ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Firing);
    if (state == "melting")
      ReflectionHelpers.SetField(furnace, "<IronMade>k__BackingField", true);
    if (state == "flooded") {
      ShaftOutTests.Pool(stood, 17);
      ShaftOutTests.Drain(stood);
    }
    if (state == "out with metal") {
      ReflectionHelpers.Invoke(furnace, "Extinguish");
      ShaftOutTests.Lay(stood, cupola ? "iiex:pig" : "iiex:burden", 640);
      ShaftOutTests.Pool(stood, 4);
    }
    return stood;
  }

  private static void AssertInOrder(string info, int taps) {
    string[] lines = info.Split(
        '\n',
        System.StringSplitOptions.RemoveEmptyEntries
      )
      .Select(l => l.Trim())
      .SkipWhile(l => !Regex.IsMatch(l, Groups[0].Pattern))
      .TakeWhile(l => !l.StartsWith("Shutter:"))
      .ToArray();
    Assert.NotEmpty(lines);
    int[] groups = [.. lines.Select(GroupOf)];
    Assert.Equal(1, groups[0]);
    Assert.Equal(groups.OrderBy(g => g), groups);
    Assert.Equal(1, groups.Count(g => g == 1));
    Assert.DoesNotContain(2, groups);
    Assert.Equal(taps, groups.Count(g => g == 4));
  }

  // Fails when two groups swap places in the hearth's text or the board's (mutant: AppendTapsLine before
  // AppendHearthLines in BuildInfo), when a second thing-wrong line is added, or when the taps line goes missing from the hearth or onto the board.
  [Theory]
  [MemberData(nameof(Cases))]
  public void The_hearth_and_the_board_read_their_groups_in_order(
    bool cupola,
    string state
  ) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var stood = Stage(cupola, state);

    AssertInOrder(FurnaceInfo.Read(stood.Furnace), taps: 1);
    var sb = new StringBuilder();
    stood.Door.GetBlockInfo(stood.World.Player().Player, sb);
    AssertInOrder(sb.ToString(), taps: 0);
  }

  // Fails when the first line names the wrong state (mutant: the banked word dropped for the lit state's).
  [Theory]
  [InlineData(true, "unlit", "Unlit")]
  [InlineData(true, "lit", "Firing, ")]
  [InlineData(true, "melting", "Melting, ")]
  [InlineData(true, "flooded", "Out, cooling: ")]
  [InlineData(true, "out with metal", "Out, cooling: ")]
  [InlineData(true, "banked", "Banked, ")]
  [InlineData(false, "unlit", "Unlit")]
  [InlineData(false, "lit", "Firing, ")]
  [InlineData(false, "melting", "Melting, ")]
  [InlineData(false, "flooded", "Out, cooling: ")]
  [InlineData(false, "out with metal", "Out, cooling: ")]
  [InlineData(false, "banked", "Banked, ")]
  public void The_first_line_names_the_state(
    bool cupola,
    string state,
    string says
  ) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var stood = Stage(cupola, state);

    string first = FurnaceInfo.Read(stood.Furnace).Split('\n')[0];

    Assert.StartsWith(says, first);
  }

  // Fails when an alpha's furnace never lit, saved at 20 C, reads as out in cold air (mutant: the Reset on load
  // dropped), or when one that burnt or is still hot is taken for it.
  [Theory]
  [InlineData(true, 20f, 0f, "Unlit")]
  [InlineData(false, 20f, 0f, "Unlit")]
  [InlineData(false, -3f, 0f, "Unlit")]
  [InlineData(false, 20f, 900f, "Out, cooling: ")]
  [InlineData(false, 640f, 0f, "Out, cooling: ")]
  public void An_older_save_reads_unlit_only_when_it_never_burnt(
    bool cupola,
    float savedC,
    float processC,
    string says
  ) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var stood = ShaftOutTests.Stand(cupola);
    ReflectionHelpers.SetProperty(stood.Furnace, "_ambientTemp", -10f);
    var tree = new TreeAttribute();
    stood.Furnace.ToTreeAttributes(tree);
    tree.SetFloat("internalTemp", savedC);
    tree.SetFloat("hbProcess", processC);

    stood.Furnace.FromTreeAttributes(tree, stood.World.World);

    string first = FurnaceInfo.Read(stood.Furnace).Split('\n')[0];
    Assert.StartsWith(says, first);
  }

  // Fails when the hearth names no reason after a choke or a banked hearth gone cold (mutant: the cause's map entry
  // returns null), which leaves the player the lack-of-coke line of an empty shaft.
  [Theory]
  [InlineData(true, OutCause.Choked, "Out: the exhaust was full")]
  [InlineData(false, OutCause.Choked, "Out: the exhaust was full")]
  [InlineData(true, OutCause.Banked, "Out: the banked hearth went cold")]
  [InlineData(false, OutCause.Banked, "Out: the banked hearth went cold")]
  public void An_out_furnace_names_the_choke_and_the_banked_cold(
    bool cupola,
    OutCause cause,
    string says
  ) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var stood = ShaftOutTests.Stand(cupola);
    ReflectionHelpers.SetField(
      stood.Furnace,
      "<LastOut>k__BackingField",
      cause
    );

    string info = FurnaceInfo.Read(stood.Furnace);

    Assert.False(stood.Furnace.CanBlowIn);
    Assert.EndsWith($": {says}", info.Split('\n')[0].Trim());
    Assert.DoesNotContain("No fuel at the tuyeres", info);
  }

  // Fails when the problem goes back to a line of its own (mutant: AppendStateLine prints the state and AppendLine
  // prints the problem after it), which makes a starved cupola's info seven lines.
  [Fact]
  public void A_starved_cupola_reads_in_six_lines_with_the_problem_on_the_state_line() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var stood = Stage(true, "melting");
    ReflectionHelpers.SetField(stood.Furnace, "_airStarved", true);

    string[] lines = FurnaceInfo
      .Read(stood.Furnace)
      .Split('\n', System.StringSplitOptions.RemoveEmptyEntries)
      .Select(l => l.Trim())
      .TakeWhile(l => !l.StartsWith("Shutter:"))
      .ToArray();

    Assert.StartsWith("Melting, ", lines[0]);
    Assert.EndsWith(": Starved for air", lines[0]);
    Assert.True(lines.Length <= 6, string.Join("\n", lines));
  }

  // Fails when an open slag notch with no canal or ladle under it says nothing (mutant: the IsSlagTap exemption back in
  // TapProblemLine) or a plugged one names it.
  [Fact]
  public void An_open_slag_notch_with_nowhere_to_pour_names_the_missing_canal() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var stood = ShaftOutTests.Stand(cupola: false);
    var slag = (FurnaceTapHole)stood.Furnace.TapAt(stood.Furnace.SlagTapPos!)!;
    stood.World.Accessor.SetBlock(0, slag.SpoutPos()!);
    stood.World.Accessor.RemoveBlockEntity(slag.SpoutPos()!);
    Assert.False(slag.HasSinkBelow());

    Assert.DoesNotContain(
      "No canal, ladle or ladle support under the tap",
      FurnaceInfo.Read(stood.Furnace, slag)
    );
    slag.SetPlugged(false);

    Assert.Contains(
      "No canal, ladle or ladle support under the tap",
      FurnaceInfo.Read(stood.Furnace, slag)
    );
  }

  // Fails when a melting hearth prints a slag line with no slag in it (mutant: the Melting state keeps the line in
  // AppendSlagLine) or drops the line while slag stands in it.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_slag_line_reads_only_while_slag_stands_in_the_hearth(
    bool cupola
  ) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var stood = Stage(cupola, "melting");

    Assert.DoesNotContain("Slag: ", FurnaceInfo.Read(stood.Furnace));
    stood.Furnace.Pool.AddLiquid(PoolMaterial.Slag, 300, 1500f);

    Assert.Contains("Slag: 300 u", FurnaceInfo.Read(stood.Furnace));
  }
}
