using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.DevTools;
using ExpandedLib.Industry;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace ExpandedLib.Tests;

/// <summary>exlib's sources under <see cref="SourceLaws"/>: exchange, rotor, facing, search,
/// tunables, container dialogs and particles; each hit is printed against the allowed and known
/// lists.</summary>
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.StaleOnExchange))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.UndrivenRotor))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.LetterFacing))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.UnguardedSearch))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.CachedTunables))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.DisplayOnlyTunables))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.UnreadTunables))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.ContainerDialogPackets))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.InlineParticles))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.AbsolutePositions))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.SharedPathEdits))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.UnaskedBreaks))]
public class SourceLawGuards(ITestOutputHelper output) {
  private static readonly Assembly[] Configs =
  [
    typeof(ExlibConfig).Assembly,
    typeof(IndustryConfig).Assembly,
    typeof(DevToolsConfig).Assembly,
  ];

  /// <summary>File and type, and why its clip runs at its own speed beside a network.</summary>
  private static readonly Dictionary<string, string> AllowedRotors = new() {
    ["BlockEntityMpBench.cs: BlockEntityMpBench"] =
      "plays its stroke clip once per job at speed 1, from the bench's job state, not from an axle angle",
  };

  /// <summary>File and <c>FromCode</c> call, and why its argument is always a full word.</summary>
  private static readonly Dictionary<string, string> AllowedFacings = new() {
    ["ExOrientation.cs: BlockFacing.FromCode(side)"] =
      "FacingFromSide maps u, d and the four horizontal letters first, so side is a word here",
    [
      "ExOrientation.cs: BlockFacing.FromCode(SideFromAngle(AngleFromSide(side), asLetter: false))"
    ] = "SideFromAngle with asLetter: false returns a full word",
    ["BlockEntityStructureFiller.cs: BlockFacing.FromCode(faceCode)"] =
      "reads back the code ToTreeAttributes writes from BlockFacing.Code, a full word",
    [
      "BlockBehaviorExOmniRotatable.cs: BlockFacing.FromCode(block.Variant[RotVariant])"
    ] =
      "vanilla's slab rot group holds the six facing words, which the behaviour writes",
    [
      "BlockBehaviorExOmniRotatable.cs: BlockFacing.FromCode(block.Variant[\"v\"])"
    ] =
      "vanilla's v group holds up, down, left and right; only up and down name a facing",
    [
      "BlockExStairs.cs: BlockFacing.FromCode(Variant[\"horizontalorientation\"])"
    ] =
      "vanilla's horizontalorientation group holds the four horizontal facing words",
  };

  /// <summary>File and member, and which edit never reaches it.</summary>
  private static readonly Dictionary<string, string> KnownTunables = new() {
    ["BEBehaviorMoltenCell.cs: BEBehaviorMoltenCell._cooldownSpeed"] =
      "no shipped cell declares cooldownSpeed, so every molten cell stamps its metal with the "
      + "MoltenCooldownDefault read when the cell was constructed; an edit reaches only cells "
      + "loaded after it",
  };

  private const string ConsumerValue =
    "a framework value for the mods built on exlib, which exlib's own sources do not read";

  /// <summary>File and value, and who reads it.</summary>
  private static readonly Dictionary<string, string> AllowedUnread = new() {
    ["ExlibConfig.cs: ExlibValues.AmbientTemperature"] =
      ConsumerValue + "; the SmokeStack sample reads it",
    ["IndustryConfig.cs: IndustryValues.MoltenMinFlowAmount"] =
      ConsumerValue
      + "; iiex BlockEntitySandCastingBed floors its transfers at it",
    ["IndustryConfig.cs: IndustryValues.MpGearMeshLoss"] =
      ConsumerValue
      + "; iiex LineGearMesh.Efficiency pays it at each line-gear mesh",
  };

  /// <summary>File and type, and why an exchange leaves nothing of its stale.</summary>
  private static readonly Dictionary<string, string> AllowedKeptMeshes = new() {
    ["BlockEntityMachineTool.cs: BlockEntityMachineTool"] =
      "its cached meshes are placed in the north frame; the motion layer of the tool that draws them turns them and "
      + "is refreshed by that tool's OnExchanged",
  };

  [Fact]
  public void A_block_entity_that_builds_for_its_facing_rebuilds_on_exchange() =>
    Assert(SourceLaws.StaleOnExchange, AllowedKeptMeshes, new());

  [Fact]
  public void A_part_beside_a_mechanical_network_takes_its_frame_from_the_angle() =>
    Assert(SourceLaws.UndrivenRotor, AllowedRotors, new());

  [Fact]
  public void A_facing_parsed_from_a_side_state_falls_back_to_its_first_letter() =>
    Assert(SourceLaws.LetterFacing, AllowedFacings, new());

  [Fact]
  public void A_block_search_is_checked_before_it_is_read() =>
    Assert(SourceLaws.UnguardedSearch, new(), new());

  [Fact]
  public void A_live_tunable_is_read_where_it_is_used() =>
    Assert(f => SourceLaws.CachedTunables(f, Configs), new(), KnownTunables);

  [Fact]
  public void A_tunable_is_read_by_more_than_its_text() =>
    Assert(f => SourceLaws.DisplayOnlyTunables(f, Configs), new(), new());

  [Fact]
  public void Every_tunable_is_read() =>
    Assert(f => SourceLaws.UnreadTunables(f, Configs), AllowedUnread, new());

  [Fact]
  public void A_container_that_opens_a_dialog_handles_its_packets() =>
    Assert(SourceLaws.ContainerDialogPackets, new(), new());

  [Fact]
  public void Particles_come_from_ExParticles() =>
    Assert(SourceLaws.InlineParticles, new(), new());

  [Fact]
  public void A_path_edit_is_made_on_a_fresh_location() =>
    Assert(SourceLaws.SharedPathEdits, new(), new());

  [Fact]
  public void A_block_gives_nothing_up_before_its_break_is_asked_about() =>
    Assert(
      SourceLaws.UnaskedBreaks,
      new() {
        ["BlockStructureFiller.cs: BlockStructureFiller"] =
          "clears the struck cell only once its principal's block is gone, and drops nothing",
      },
      new()
    );

  [Fact]
  public void A_saved_position_goes_through_SavedOffset() =>
    Assert(
      SourceLaws.AbsolutePositions,
      new() {
        ["CellBoxes.cs: CellBoxes.WriteTo"] =
          "writes a definition, whose reaches are offsets from the principal",
        [
          "BlockEntityStructureFiller.cs: BlockEntityStructureFiller.ToTreeAttributes"
        ] = "cx, cy and cz keep an older save's link that names no principal",
        ["HeldState.cs: HeldState.Write"] = CheckpointFile,
        ["ScenarioPlayer.cs: ScenarioPlayer.Write"] = CheckpointFile,
        ["SetupPack.cs: SetupPack.Write"] = CheckpointFile,
      },
      new()
    );

  // Fails when a footprint is checked with the two-argument CanPlace, which asks no land claim, outside the
  // room rule the claim is added to.
  [Fact]
  public void A_footprint_is_checked_for_the_player_who_lays_it() {
    const string call = "StructureFillers.CanPlace(";
    IEnumerable<string> mods = Directory
      .EnumerateDirectories(Path.Combine(RepoPaths.Root, "mods"))
      .Select(mod => Path.Combine(mod, "src"))
      .Where(Directory.Exists)
      .SelectMany(Sources);
    int read = 0;
    List<string> unasked = [];
    foreach (string file in Sources().Concat(mods)) {
      string code = HarnessUse.CodeOnly(File.ReadAllText(file));
      for (
        int at = code.IndexOf(call, StringComparison.Ordinal);
        at >= 0;
        at = code.IndexOf(call, at + 1, StringComparison.Ordinal)
      ) {
        read++;
        if (ArgumentCount(code, at + call.Length) == 2 && !RoomRule(code, at))
          unasked.Add(
            Path.GetFileName(file) + ": " + code[at..].Split('\n')[0]
          );
      }
    }
    Xunit.Assert.True(read > 0);
    Xunit.Assert.Empty(unasked);
  }

  private static bool RoomRule(string code, int at) =>
    Regex.IsMatch(
      code[..at],
      @"\bHasRoom(At)?\(\s*IWorldAccessor world,\s*BlockPos pos\s*\)\s*=>\s*$"
    );

  // The arguments of the call whose list opens before from, a trailing comma not counted.
  private static int ArgumentCount(string code, int from) {
    int depth = 0;
    int count = 1;
    for (int i = from; i < code.Length; i++) {
      char c = code[i];
      if (c is '(' or '[' or '{')
        depth++;
      else if (c is ')' or ']' or '}') {
        if (depth-- == 0)
          break;
      } else if (c == ',' && depth == 0)
        count++;
    }
    return count;
  }

  private const string CheckpointFile =
    "a scenario checkpoint's JSON beside the saved world it is read back over, in no block's tree";

  private void Assert(
    Func<IEnumerable<string>, IReadOnlyList<string>> law,
    Dictionary<string, string> allowed,
    Dictionary<string, string> known
  ) {
    IReadOnlyList<string> files = Premise.NotEmpty(Sources(), "exlib sources");
    IReadOnlyList<string> findings = law(files);
    output.WriteLine($"{files.Count} files, {findings.Count} hits");
    foreach (string finding in findings) {
      string key = SourceLaws.Key(finding);
      output.WriteLine(
        allowed.TryGetValue(key, out string? reason)
          ? $"allowed: {finding} ({reason})"
        : known.TryGetValue(key, out string? defect)
          ? $"known: {finding} ({defect})"
        : $"unlisted: {finding}"
      );
    }
    FindingLists.Assert(findings, allowed, known, SourceLaws.Key);
  }

  private static string[] Sources() =>
    Sources(Path.Combine(RepoPaths.Root, "lib", "src"));

  private static string[] Sources(string root) =>
    Directory
      .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
      .Where(f =>
        !f.Contains("/bin/", StringComparison.Ordinal)
        && !f.Contains("/obj/", StringComparison.Ordinal)
      )
      .ToArray();
}
