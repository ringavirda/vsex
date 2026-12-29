using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

public partial class LongFlaskCopeTests {
  private const float Hot = 1500f;

  public static TheoryData<string, string> CoredPatterns() {
    var data = new TheoryData<string, string>();
    foreach (var (type, mold, _) in CastingJobSpecs.Molds())
      foreach (JToken station in mold["stations"]!)
        if (station["core"] != null)
          data.Add((string)station["size"]!, type);
    return data;
  }

  [Theory]
  [MemberData(nameof(CoredPatterns))]
  // Fails when a state of a cored pattern prints over StatusLaw.MaxLines lines, or two of them name the core.
  public void A_cored_pattern_names_its_core_on_one_line_of_six(
    string station,
    string type
  ) {
    List<(string State, string[] Lines)> states = station switch {
      "longflask" => LongStates(type),
      "pitflask" => PitStates(type),
      _ => throw new InvalidOperationException($"no rig for {station}"),
    };

    Assert.Contains(
      states,
      s => s.Lines.Contains("exlib:sandstation-rightunjoined")
    );
    Assert.Empty(
      states
        .Where(s =>
          s.Lines.Length > StatusLaw.MaxLines
          || s.Lines.Count(l => CoreWord().IsMatch(l)) > 1
        )
        .Select(s => $"{s.State}: {string.Join(" | ", s.Lines)}")
    );
  }

  [System.Text.RegularExpressions.GeneratedRegex(
    "core",
    RegexOptions.IgnoreCase
  )]
  private static partial Regex CoreWord();

  // Every state of one long flask cast, with canals at both cells of its face, cored and then left empty.
  private static List<(string, string[])> LongStates(string type) {
    var states = new List<(string, string[])>();
    foreach (bool cored in new[] { true, false }) {
      Rig rig = PayAll();
      void Read(string state) =>
        states.Add(($"{state}, cored {cored}", LinesOf(rig)));

      Use(rig, "sand", "iiex:" + GreenSandItemDefinitions.Code);
      BlockEntityMoltenCanal[] canals =
      [
        .. BlockEntitySandStation
          .LaunderFacesOf(rig.Block)
          .Where(f => f.Side != null)
          .Select(f => CanalAcross(rig.World, Origin, f)),
      ];
      Assert.Equal(2, canals.Length);
      Use(rig, "sand", ShippedPattern(rig, type));
      Assert.Equal(1, rig.Flask.Pressed);
      Read("pressed");
      if (cored) {
        Use(rig, "sand", DryCoreOf(type));
        Read("core set");
      }
      Use(rig, "cope", (ItemStack?)null);
      Read("cope shut");
      Use(rig, "cope", "iiex:" + GreenSandItemDefinitions.Code);
      Read("cope rammed");
      Wedge(rig, "cramp1");
      Wedge(rig, "cramp2");
      Read("wedged");

      rig.World.RegisterItem(CoredMetal, 950f);
      var cell = rig.Flask.GetBehavior<BEBehaviorMoltenCell>()!;
      Interrupted(
        rig.World,
        canals[0],
        cell,
        () => Tick(rig),
        () => Read("pouring")
      );
      Read("poured");
      Tick(rig);
      rig.World.AdvanceHours(200);
      Tick(rig);
      Read("hardened");
      Wedge(rig, "cramp1");
      Wedge(rig, "cramp2");
      Use(rig, "cope", (ItemStack?)null);
      Assert.True(rig.Flask.CopeOpen);
      Read("cope lifted");
    }
    return states;
  }

  // Every state of one pit flask cast, over each count of pieces pressed and cored.
  private static List<(string, string[])> PitStates(string type) {
    var states = new List<(string, string[])>();
    for (int cored = 0; ; cored++) {
      var rig = CastingCellScenes.RammedFullPitFlask();
      BlockEntityMoltenCanal[] canals =
      [
        .. BlockEntitySandStation
          .LaunderFacesOf(rig.Cell.Block)
          .Where(f => f.Side != null)
          .Select(f => rig.CanalAt(f.Side!.Value)),
      ];
      void Read(string state) {
        var dsc = new StringBuilder();
        rig.Cell.GetBlockInfo(rig.Player, dsc);
        states.Add(($"{state}, cored {cored}", Split(dsc.ToString())));
      }

      ItemStack pattern = rig.ShippedPatternStack(type);
      rig.Interact(pattern);
      string core = rig.Cell.Spec!.Core!;
      int pieces = rig.Cell.Spec.Pieces;
      for (int i = 1; i < pieces; i++) {
        Read($"{i} pressed");
        rig.Interact(pattern);
      }
      Assert.Equal(pieces, rig.Cell.Pressed);
      Read("pressed");
      for (int i = 0; i < cored; i++) {
        rig.Interact(rig.CoreStack(core));
        Read("core set");
      }

      var cell = rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!;
      Interrupted(
        rig.World,
        canals[0],
        cell,
        () => rig.Tick(),
        () => Read("pouring")
      );
      Read("poured");
      rig.CoolToHardened();
      Read("hardened");
      if (cored == pieces)
        return states;
    }
  }

  private static BlockEntityMoltenCanal CanalAcross(
    TestWorld world,
    BlockPos principal,
    LaunderFace face
  ) {
    BlockPos at = principal
      .AddCopy(face.Offset.X, face.Offset.Y, face.Offset.Z)
      .Add(face.Facing);
    var block = TestBlocks.Configure(
      new BlockMoltenCanal(),
      "iiex:molten-canal-straight-ns",
      9142,
      ("type", "straight"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("ns");
    var canal = new BlockEntityMoltenCanal { Pos = at, Block = block };
    world.Place(at, block, canal);
    world.Attach(canal);
    return canal;
  }

  // Half the pour, a stop long enough to shut it cold, then the rest.
  private static void Interrupted(
    TestWorld world,
    BlockEntityMoltenCanal canal,
    BEBehaviorMoltenCell cell,
    Action tick,
    Action read
  ) {
    void Pour(int until) {
      for (int t = 0; t < 400 && cell.CellAmount < until; t++) {
        canal.PushMetalRaw(
          Math.Min(
            until - cell.CellAmount - canal.CellAmount,
            canal.MaxUnitCapacity - canal.CellAmount
          ),
          CoredMetal,
          Hot,
          world.World
        );
        tick();
      }
    }

    Pour(cell.MaxUnitCapacity / 2);
    read();
    for (int t = 0; t < 30; t++)
      tick();
    Pour(cell.MaxUnitCapacity);
    Assert.Equal(cell.MaxUnitCapacity, cell.CellAmount);
  }
}
