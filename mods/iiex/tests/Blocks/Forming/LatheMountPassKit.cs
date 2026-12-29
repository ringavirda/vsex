using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The stands and passes the lathe's mount and pass tests share; each test class owns a world of its own, whose
/// cells run out after a few dozen stands.</summary>
public abstract class LatheMountPassKit : IClassFixture<IiexWorld> {
  protected const string Blank = "test:blank";
  protected const string Other = "test:other";
  protected const string Turned = "test:turned";
  protected const string OtherTurned = "test:turned2";
  protected const string Chips = "test:chips";
  protected const string Slug = "iiex:bushblank-brass";

  protected readonly LatheStationTests _lathe;

  protected LatheMountPassKit(IiexWorld shared) {
    _lathe = new LatheStationTests(shared);
    _lathe.World.RegisterItem(OtherTurned);
  }

  internal LatheStationTests.Stand Stood() =>
    _lathe.Stood(
      true,
      LatheStationTests.Job(Blank, Turned, clip: "feed-l1"),
      LatheStationTests.Job(Other, OtherTurned, clip: "feed-l4")
    );

  internal ItemSlot Slot(string code) =>
    _lathe.Player(_lathe.Stack(code)).ActiveSlot;

  internal static string? Piece(LatheStationTests.Stand s) =>
    LatheStationTests.Piece(s);

  // Ticks the lathe long enough for any wind-in or run home to finish.
  internal void Settle() {
    for (int i = 0; i < 120; i++)
      _lathe.World.FireBlockEntityTicks(0.25f);
  }

  // Holds the turret until the mounted piece is cut through.
  internal void Cut(LatheStationTests.Stand s) {
    _lathe.Turn(s);
    _lathe.WindIn(s);
    TestPlayer player = _lathe.Player();
    Assert.True(_lathe.Start(s, player, BlockLathe.TurretControl));
    for (int i = 0; i < 400 && Piece(s) == Blank; i++) {
      _lathe.Step(s, player, BlockLathe.TurretControl);
      _lathe.World.FireBlockEntityTicks(0.25f);
    }
    _lathe.Stop(s, player, BlockLathe.TurretControl);
    Assert.Equal(Turned, Piece(s));
  }

  // A lathe whose last pass ended at the far end, nothing mounted, set for Blank.
  internal LatheStationTests.Stand AtTheFarEnd() {
    LatheStationTests.Stand s = Stood();
    _lathe.Mount(s);
    Cut(s);
    s.Lathe.TakeFromChuck();
    _lathe.Second(3);
    Assert.True(s.Lathe.Far);
    return s;
  }

  // Mounts Blank on a lathe at either end and holds the turret until the pass is part cut.
  internal (LatheStationTests.Stand S, TestPlayer Player) PartCut(bool far) {
    LatheStationTests.Stand s = far ? AtTheFarEnd() : Stood();
    _lathe.Mount(s);
    _lathe.Turn(s);
    _lathe.WindIn(s);
    TestPlayer player = _lathe.Player();
    Assert.True(_lathe.Start(s, player, BlockLathe.TurretControl));
    for (int i = 0; i < 400 && s.Lathe.Progress < 0.3; i++) {
      _lathe.Step(s, player, BlockLathe.TurretControl);
      _lathe.World.FireBlockEntityTicks(0.25f);
    }
    Assert.InRange(s.Lathe.Progress, 0.3, 0.9);
    return (s, player);
  }
}
