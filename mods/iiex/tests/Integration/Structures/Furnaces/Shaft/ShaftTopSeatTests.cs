using System.Collections.Generic;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A shaft furnace's top held over its hearth goes over the shaft from any cell of the 3x3 it fills, with
/// its door on the side chosen.</summary>
public class ShaftTopSeatTests {
  private static readonly string[] Sides = ["n", "e", "s", "w"];

  // The eight ring cells, the middle, and the middle one course down, as aimed at from inside the shaft.
  private static readonly Vec3i[] Aims =
  [
    new(-1, 0, -1),
    new(0, 0, -1),
    new(1, 0, -1),
    new(-1, 0, 0),
    new(0, 0, 0),
    new(1, 0, 0),
    new(-1, 0, 1),
    new(0, 0, 1),
    new(1, 0, 1),
    new(0, -1, 0),
  ];

  private sealed class Scene {
    private readonly BlockLaws.Sites _sites = new();

    public Scene(bool cupola) {
      Cupola = cupola;
      World = BlockLaws.Stand(
        BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
        BlockLawGuards.Assemblies,
        BlockLawGuards.Prepare
      );
      Player = World.Player("placer");
      Player.GameMode = EnumGameMode.Survival;
      Player.Entity.LocalEyePos.Returns(new Vec3d());
      Held = Block(cupola ? "cupolatop-n" : "coldblasttop-n");
      // Stands in for the laid wall a player aims at.
      Wall = Block("puddlingroof-n");
    }

    public bool Cupola { get; }
    public TestWorld World { get; }
    public TestPlayer Player { get; }
    public Block Held { get; }
    public Block Wall { get; }
    public int Height => Cupola ? 5 : 10;

    public Block Block(string path) {
      Block block = World.World.GetBlock(
        new AssetLocation($"iiex:furnace-{path}")
      );
      Assert.NotNull(block);
      return block;
    }

    /// <summary>A cell with nothing built round it.</summary>
    public BlockPos Site() => _sites.Next();

    public Block Top(string side) =>
      Block($"{(Cupola ? "cupolatop" : "coldblasttop")}-{side}");

    /// <summary>A hearth turned to <paramref name="side"/> on a fresh site, and the cell over its shaft where the
    /// middle of a top goes.</summary>
    public (BlockEntityShaftFurnace Furnace, BlockPos Throat) Hearth(
      string side
    ) {
      BlockPos at = _sites.Next();
      Block block = Block(
        $"{(Cupola ? "cupolahearth" : "coldblasthearth")}-{side}"
      );
      BlockEntityShaftFurnace furnace = Cupola
        ? new BlockEntityCupolaFurnace()
        : new BlockEntityBlastFurnaceCold();
      furnace.Pos = at;
      furnace.Block = block;
      World.Place(at, block, furnace);
      World.Attach(furnace);
      return (furnace, at.UpCopy(Height));
    }

    /// <summary>The selection a click on the wall under <paramref name="cell"/>, or in the shaft's mouth on the
    /// wall beside it, is made with; <c>Aimed</c> before the game offsets it, <c>Placing</c> after.</summary>
    public (BlockSelection Aimed, BlockSelection Placing) Click(
      BlockPos cell,
      bool mouth
    ) {
      BlockFacing face = mouth ? BlockFacing.WEST : BlockFacing.UP;
      BlockPos wall = cell.AddCopy(face.Opposite);
      World.Accessor.SetBlock(Wall.BlockId, wall);
      var hit = new Vec3d(0.5, 0.5, 0.5);
      return (
        new BlockSelection {
          Position = wall,
          Face = face,
          HitPosition = hit,
        },
        new BlockSelection {
          Position = cell.Copy(),
          Face = face,
          HitPosition = hit,
          DidOffset = true,
        }
      );
    }

    public void Stand(BlockPos at, Vec3d eye) =>
      Player.Entity.Pos.SetPos(at.X + eye.X, at.Y + eye.Y, at.Z + eye.Z);

    public bool Place(BlockSelection placing, out string failure) {
      string code = "";
      bool went = Held.TryPlaceBlock(
        World.World,
        Player.Player,
        new ItemStack(Held),
        placing.Clone(),
        ref code
      );
      failure = code;
      return went;
    }

    public BlockPos? TopAt(BlockPos throat) {
      for (int dx = -1; dx <= 1; dx++)
        for (int dz = -1; dz <= 1; dz++)
          if (World.GetBlock(throat.AddCopy(dx, 0, dz)) is BlockShaftTop)
            return throat.AddCopy(dx, 0, dz);
      return null;
    }

    public void Choose(string side) =>
      MegablockStands.Choose(World.World, Player.Player, Held, Top(side));
  }

  // Fails when a turned top is not slid over the shaft (mutant: MegablockPlacing.Try or BlockShaftTop.PlacingCell
  // keeps the aimed cell), or when the outline, the ghost or Landed keep it (mutant: Seated returns its argument).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_turned_top_stands_over_the_shaft_from_every_cell(bool cupola) {
    var scene = new Scene(cupola);
    var findings = new List<string>();

    foreach (string hearth in Sides)
      foreach (string chosen in Sides)
        foreach (Vec3i aim in Aims) {
          var (furnace, throat) = scene.Hearth(hearth);
          BlockPos cell = throat.AddCopy(aim.X, aim.Y, aim.Z);
          var (aimed, placing) = scene.Click(cell, aim.Y < 0);
          scene.Stand(cell, ClickPlacementLawGuards.Looks[0].Eye);
          scene.Choose(chosen);
          string name = $"{hearth} hearth, {chosen} top, aimed at {aim}";

          var (clear, refuse) = CollectibleBehaviorMegablockPreview.Footprint(
            scene.World.World,
            scene.Held,
            scene.Player.Player,
            aimed
          );
          var shape = CollectibleBehaviorMegablockPreview.Aim(
            scene.World.World,
            scene.Held,
            scene.Player.Player,
            aimed
          );
          scene.World.Accessor.SetBlock(0, aimed.Position);
          if (!scene.Place(placing, out string failure)) {
            findings.Add($"{name}: refused {failure}");
            continue;
          }

          var door = (BlockShaftTop)scene.Top(chosen);
          BlockPos principal = throat.AddCopy(door.DoorFace);
          if (scene.World.GetBlock(principal).Id != door.Id) {
            findings.Add($"{name}: stands at {scene.TopAt(throat)}");
            continue;
          }
          HashSet<BlockPos> taken =
          [
            principal,
        .. MegablockFootprint
          .Of(door)!
          .ReservedCellsAt(scene.World.World, principal)
          .Select(c => c.Pos),
      ];
          if (refuse.Count > 0 || !taken.SetEquals(clear))
            findings.Add($"{name}: the outline is elsewhere");
          if (shape?.Cell.Equals(principal) != true)
            findings.Add($"{name}: the ghost is at {shape?.Cell}");
          BlockPos landed = IMegablockFootprint.Landed(
            scene.World.World,
            scene.Held,
            cell
          );
          if (!landed.Equals(principal))
            findings.Add($"{name}: Landed says {landed}");

          if (furnace is BlockEntityBlastFurnaceCold blast)
            FurnaceLayoutRig.BandHearth(blast);
          else if (furnace is BlockEntityCupolaFurnace melter)
            FurnaceLayoutRig.HoopHearth(scene.World, melter);
          if (
            scene.World.Accessor.GetBlockEntity(principal)
            is BlockEntityTunnelDoor part
          ) {
            if (cupola)
              FurnaceLayoutRig.HoopTop(scene.World, part);
            else
              FurnaceLayoutRig.BandTop(part);
          }
          StructureRig
            .Around(
              scene.World,
              furnace,
              (
                cupola
                  ? BlockCupolaHearth.Definitions("iiex")
                  : BlockColdBlastHearth.Definitions("iiex")
              ).Single(),
              ((IFillerHost)furnace.Block).StructureAngle
            )
            .Complete();
          if (furnace.ChargeDoorEntity?.Pos.Equals(principal) != true)
            findings.Add($"{name}: the furnace reads no door there");
        }

    Assert.Empty(findings);
  }

  // Fails when the first look ignores the door cell aimed at (mutant: BlockShaftTop.PlacedBlock calls only the
  // base), or gives a corner or the shaft a side of its own.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void An_unturned_top_takes_the_door_cell_aimed_at(bool cupola) {
    var scene = new Scene(cupola);
    var findings = new List<string>();

    foreach (string hearth in Sides)
      foreach (Vec3i aim in Aims)
        foreach ((string look, Vec3d eye) in ClickPlacementLawGuards.Looks) {
          var (_, throat) = scene.Hearth(hearth);
          BlockPos cell = throat.AddCopy(aim.X, aim.Y, aim.Z);
          var (aimed, placing) = scene.Click(cell, aim.Y < 0);
          scene.Stand(cell, eye);
          scene.World.Accessor.SetBlock(0, aimed.Position);
          string name = $"{hearth} hearth, aimed at {aim}, from the {look}";

          if (!scene.Place(placing, out string failure)) {
            findings.Add($"{name}: refused {failure}");
            continue;
          }
          BlockPos? at = scene.TopAt(throat);
          var top = at == null ? null : scene.World.GetBlock(at) as BlockShaftTop;
          bool named = System.Math.Abs(aim.X) + System.Math.Abs(aim.Z) == 1;
          BlockFacing want = named
            ? BlockFacing.FromNormal(new Vec3i(aim.X, 0, aim.Z))
            : BlockFacing.FromCode(look);
          if (top?.DoorFace != want || !at!.Equals(throat.AddCopy(want)))
            findings.Add($"{name}: {top?.Code} at {at}, not {want.Code}");
        }

    Assert.Empty(findings);
  }

  // Fails when the room is read at the aimed cell (mutant: MegablockPlacing.Try keeps the aimed cell), or a block
  // round the chimney is not named (mutant: layers 3 and 4 of the cupola top's footprint with the middle alone).
  [Theory]
  [InlineData(false, 0)]
  [InlineData(true, 0)]
  [InlineData(true, 3)]
  [InlineData(true, 4)]
  public void A_taken_cell_over_the_shaft_refuses_the_top(bool cupola, int up) {
    var scene = new Scene(cupola);
    foreach (string chosen in Sides) {
      var (_, throat) = scene.Hearth("n");
      BlockPos cell = throat.AddCopy(-1, 0, -1);
      BlockPos taken = throat.AddCopy(1, up, 1);
      var (aimed, placing) = scene.Click(cell, false);
      scene.World.Accessor.SetBlock(scene.Wall.BlockId, taken);
      scene.Stand(cell, ClickPlacementLawGuards.Looks[0].Eye);
      scene.Choose(chosen);

      var (_, refuse) = CollectibleBehaviorMegablockPreview.Footprint(
        scene.World.World,
        scene.Held,
        scene.Player.Player,
        aimed
      );
      var shape = CollectibleBehaviorMegablockPreview.Aim(
        scene.World.World,
        scene.Held,
        scene.Player.Player,
        aimed
      );
      scene.World.Accessor.SetBlock(0, aimed.Position);

      Assert.Equal([taken], refuse);
      Assert.Equal(ExlibLang.MegablockRefusedRoom, shape?.Reason);
      Assert.False(scene.Place(placing, out string failure));
      Assert.Equal("notenoughspace", failure);
      Assert.Null(scene.TopAt(throat));
    }
  }

  // Fails when the server refuses a top for the block in the shaft's mouth it is aimed at, or takes that block
  // (mutant: ignoreServerReplaceableTest dropped from the tops).
  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public void The_server_lays_a_top_aimed_into_the_mouth(
    bool cupola,
    bool taken
  ) {
    var scene = new Scene(cupola);
    var (_, throat) = scene.Hearth("n");
    BlockPos mouth = throat.DownCopy();
    var (_, placing) = scene.Click(mouth, true);
    if (taken)
      scene.World.Accessor.SetBlock(scene.Wall.BlockId, mouth);
    int stood = scene.World.GetBlock(mouth).Id;
    scene.Stand(mouth, ClickPlacementLawGuards.Looks[0].Eye);
    scene.Player.Hold(new ItemStack(scene.Held));

    Assert.Null(ServerPlacing.Refusal(scene.World, scene.Player, placing));

    Assert.NotNull(scene.TopAt(throat));
    Assert.Equal(stood, scene.World.GetBlock(mouth).Id);
  }

  // Fails when a taken, claimed or entered cell is built in, or one is not given back (mutants: Refusal answers
  // null, GiveBack dropped from MegablockPlacing.Try, or the principal alone given back).
  [Theory]
  [InlineData(false, "notenoughspace")]
  [InlineData(false, "claimed")]
  [InlineData(false, "entityintersecting")]
  [InlineData(true, "notenoughspace")]
  [InlineData(true, "claimed")]
  [InlineData(true, "entityintersecting")]
  public void The_server_gives_back_every_cell_of_a_refused_top(
    bool cupola,
    string refusal
  ) {
    var scene = new Scene(cupola);
    var (_, throat) = scene.Hearth("n");
    BlockPos mouth = throat.DownCopy();
    var (_, placing) = scene.Click(mouth, true);
    scene.World.Accessor.SetBlock(scene.Wall.BlockId, mouth);
    scene.Stand(mouth, ClickPlacementLawGuards.Looks[0].Eye);
    scene.Choose("n");
    scene.Player.Hold(new ItemStack(scene.Held));
    var top = (BlockShaftTop)scene.Top("n");
    BlockPos seat = top.PlacingCell(scene.World.World, top, placing);
    BlockPos[] cells =
    [
      seat,
      .. top.ReservedCellsAt(scene.World.World, seat).Select(c => c.Pos),
    ];
    BlockPos corner = throat.AddCopy(1, 0, 1);
    if (refusal == "notenoughspace")
      scene.World.Accessor.SetBlock(scene.Wall.BlockId, corner);
    else if (refusal == "claimed")
      scene
        .World.World.Claims.TestAccess(
          Arg.Any<IPlayer>(),
          Arg.Is<BlockPos>(p => p.Equals(corner)),
          Arg.Any<EnumBlockAccessFlags>()
        )
        .Returns(EnumWorldAccessResponse.LandClaimed);
    else
      scene
        .World.World.GetIntersectingEntities(
          Arg.Any<BlockPos>(),
          Arg.Any<Cuboidf[]>(),
          Arg.Any<ActionConsumable<Entity>>()
        )
        .Returns(call =>
          call.ArgAt<BlockPos>(0).Equals(corner) ? new Entity[1] : []
        );
    scene.World.Accessor.ClearReceivedCalls();

    Assert.Equal(
      refusal,
      ServerPlacing.Refusal(scene.World, scene.Player, placing)
    );

    Assert.Null(scene.TopAt(throat));
    Assert.Contains(corner, cells);
    foreach (BlockPos cell in cells)
      scene.World.Accessor.Received().MarkBlockDirty(cell);
  }

  // Fails when the outline shown for a missing top leaves out a cell of its chimney or names one twice (mutant:
  // IncompleteOutline adds the layout's own cells over the part's).
  [Fact]
  public void A_missing_cupola_top_is_outlined_with_its_whole_chimney() {
    var scene = new Scene(true);
    foreach (string side in Sides) {
      var (furnace, throat) = scene.Hearth(side);
      StructureRig.Around(
        scene.World,
        furnace,
        BlockCupolaHearth.Definitions("iiex").Single(),
        ExOrientation.AngleFromSide(side)
      );
      furnace.Api = scene.World.ClientApi;

      List<BlockPos> outline =
      [
        .. furnace.IncompleteOutline().Select(c => c.At),
      ];

      foreach (int y in new[] { 3, 4 })
        foreach (int x in new[] { -1, 0, 1 })
          foreach (int z in new[] { -1, 0, 1 })
            Assert.Single(outline, at => at.Equals(throat.AddCopy(x, y, z)));
    }
  }

  // Fails when a top slides with no hearth of its own under the aimed cell (mutant: BlockShaftTop.OverHearth
  // answers true, or takes any furnace hearth).
  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public void A_top_away_from_its_hearth_stands_where_aimed(
    bool cupola,
    bool otherHearth
  ) {
    var scene = new Scene(cupola);
    foreach (string chosen in Sides) {
      BlockPos throat = scene.Site().UpCopy(scene.Height);
      if (otherHearth)
        scene.World.Accessor.SetBlock(
          scene.Block(cupola ? "coldblasthearth-n" : "cupolahearth-n").BlockId,
          throat.DownCopy(scene.Height)
        );
      BlockPos cell = throat.AddCopy(1, 0, 1);
      var (aimed, placing) = scene.Click(cell, false);
      scene.Stand(cell, ClickPlacementLawGuards.Looks[0].Eye);
      scene.Choose(chosen);
      scene.World.Accessor.SetBlock(0, aimed.Position);

      Assert.True(scene.Place(placing, out string failure), failure);
      Assert.Equal(scene.Top(chosen).Id, scene.World.GetBlock(cell).Id);
      scene.World.Accessor.SetBlock(0, cell);
    }
  }
}
