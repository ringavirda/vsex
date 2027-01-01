using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The cells, boxes and ports a refit adds to a standing machine and takes with it.</summary>
[Collection("WorldState")]
public class RefitCellTests {
  private const string Hood = "refitcell:hood";
  private const string Port = "\"portFace\": \"e\", \"portNetwork\": \"steam\"";

  // The bed and (1, 0, 0) are the machine's, (0, 0, 1) and (0, 1, 1) the hood's.
  private const string Layout = """
    {
      "schema": 1,
      "stages": [
        { "name": "placed", "elements": ["Root/Bed"] },
        { "name": "refitcell:hood/sheets", "elements": ["Root/Hood"] },
        { "name": "refitcell:hood/collar", "elements": ["Root/Collar"] }
      ],
      "cells": [
        { "at": [0, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 8, 16] }] },
        { "at": [1, 0, 0], "collision": [
          { "box": [0, 0, 0, 16, 4, 16], "until": "refitcell:hood/sheets" },
          { "box": [0, 0, 0, 16, 8, 16], "stage": "refitcell:hood/sheets" }] },
        { "at": [0, 0, 1], "collision": [{ "box": [0, 0, 0, 16, 8, 16], "stage": "refitcell:hood/sheets" }] },
        { "at": [0, 1, 1], "collision": [{ "box": [0, 0, 0, 16, 16, 16], "stage": "refitcell:hood/collar" }] }
      ]
    }
    """;

  private static readonly BlockPos At = new(10, 1, 10, 0);
  private static readonly BlockPos Side = At.AddCopy(1, 0, 0);
  private static readonly BlockPos First = At.AddCopy(0, 0, 1);
  private static readonly BlockPos Second = At.AddCopy(0, 1, 1);

  static RefitCellTests() {
    System.Func<AssetLocation, string?>? repository = LayoutTexts.Fallback;
    LayoutTexts.Fallback = at =>
      at.ToString() == "refitcell:layouts/hearth.json"
        ? Layout
        : repository?.Invoke(at);
  }

  private sealed class Entity : BlockEntity { }

  private sealed class Site {
    public readonly TestWorld World = new();
    public readonly TestPlayer Player;
    public readonly BlockFilledMegastructure Block = new();
    public readonly Entity Machine = new();
    public readonly ExRightClickConstructable Rcc;

    public Site(
      bool refits = true,
      bool opens = false,
      int turn = 0,
      ITreeAttribute? saved = null
    ) {
      World.RegisterItem("test:plate");
      LayoutTexts.ResetForWorld();
      World.Register(World.Filler);
      World.RegisterBlockEntityFactory(
        "test.Filler",
        () => new BlockEntityStructureFiller()
      );
      World.Filler.EntityClass = "test.Filler";
      Player = World.Player();
      Player.GameMode = EnumGameMode.Survival;
      var stages = new ConstructionStages().Stage("placed", _ => { });
      if (refits)
        stages.Refit(
          Hood,
          "smoke",
          "test:diagram",
          r =>
            (opens ? r.OpensPortAt(1, 0, 0) : r.ClosesPortAt(1, 0, 0))
              .Stage("sheets", s => s.Require("test:plate", 2))
              .Stage("collar", s => s.Require("test:plate", 1))
        );
      var properties = new JsonObject(stages.Build());
      TestBlocks.Configure(Block, "refitcell:hearth", 741);
      Block.Attributes = new JsonObject(
        new JObject {
          ["layout"] = "refitcell:hearth",
          ["fillerOffsets"] = JArray.Parse(
            $$"""[{ "x": 1, "y": 0, "z": 0, {{Port}} }, { "x": 0, "y": 0, "z": 1, {{Port}} }]"""
          ),
        }
      );
      if (turn != 0)
        Block.Attributes.Token["structureTurn"] = turn;
      Block.BlockEntityBehaviors =
      [
        new BlockEntityBehaviorType
        {
          Name = nameof(ExRightClickConstructable),
          properties = properties,
        },
      ];
      World.Place(At, Block, Machine);
      World.Initialize(Machine);
      Block.EntityClass = "test.Machine";
      Rcc = new ExRightClickConstructable(Machine);
      Machine.Behaviors.Add(Rcc);
      if (saved != null)
        Rcc.FromTreeAttributes(saved, World.World);
      Rcc.Initialize(World.Api, properties);
      StructureFillers.PlaceFillers(
        World.World,
        At,
        Block.ReservedCellsAt(World.World, At)
      );
    }

    public void Pay() {
      Player.Hold(
        new ItemStack(World.World.GetItem(new AssetLocation("test:plate")), 4)
      );
      var handling = EnumHandling.PassThrough;
      Rcc.OnBlockInteractStart(
        World.World,
        Player.Player,
        new BlockSelection { Position = At },
        ref handling
      );
    }

    public void Load(params BlockPos[] positions) {
      var sweep = new FootprintAtLoad();
      ReflectionHelpers.SetField(sweep, "_sapi", World.Api);
      ReflectionHelpers.Invoke(sweep, "EnsureInitialized");
      foreach (BlockPos at in positions)
        ReflectionHelpers.Invoke(sweep, "VisitCell", World.Accessor, at, 0);
      sweep.Run();
    }

    public BlockEntityStructureFiller? Cell(BlockPos at) =>
      World.Accessor.GetBlockEntity(at) as BlockEntityStructureFiller;

    public float[] Tops(BlockPos at) =>
      [
        .. (
          ControlBoxes.Collision(World.Filler, World.Accessor, at)
          ?? World.Filler.GetCollisionBoxes(World.Accessor, at)
          ?? []
        ).Select(b => b.Y2),
      ];
  }

  // Fails when cells are claimed a stage at a time, or not cleared with the machine.
  [Fact]
  public void First_payment_fills_every_new_cell_and_breaking_clears_them() {
    var site = new Site();
    Assert.Null(site.Rcc.MarkRefit(Hood).Code);
    Assert.Null(site.Cell(First));

    site.Pay();

    Assert.Equal(At, site.Cell(First)?.Principal);
    Assert.Equal(At, site.Cell(Second)?.Principal);
    StructureFillers.RemoveFillers(
      site.World.World,
      At,
      site.Block.ReservedCellsAt(site.World.World, At)
    );
    Assert.Null(site.Cell(First));
    Assert.Null(site.Cell(Second));
  }

  // Fails when the first payment does not ask the cells of a later stage.
  [Fact]
  public void Block_in_a_new_cell_refuses_the_first_payment() {
    var site = new Site();
    Assert.Null(site.Rcc.MarkRefit(Hood).Code);
    site.World.Place(
      Second,
      TestBlocks.Configure(new Block(), "test:rock", 742)
    );

    site.Pay();

    Assert.Equal(ExRefitState.Marked, site.Rcc.RefitStateOf(Hood));
    Assert.Null(site.Cell(First));
  }

  // Fails when the span reads the base stage, or a box of a refit stands before its own stage.
  [Fact]
  public void Boxes_follow_the_refits_stages() {
    var site = new Site();
    Assert.Equal([0.25f], site.Tops(Side));
    site.Rcc.MarkRefit(Hood);

    site.Pay();

    Assert.Equal([0.5f], site.Tops(Side));
    Assert.Equal([0.5f], site.Tops(First));
    Assert.Empty(site.Tops(Second));
    site.Pay();
    Assert.Equal([1f], site.Tops(Second));
  }

  // Fails when ports change at the first stage, or are not given back with the refit.
  [Fact]
  public void Ports_change_at_the_last_stage_and_go_back_with_the_refit() {
    var site = new Site();
    site.Rcc.MarkRefit(Hood);
    site.Pay();
    Assert.Equal("e", site.Cell(Side)!.PortFace);
    Assert.Null(site.Cell(First)!.PortFace);

    site.Pay();

    Assert.Equal(ExRefitState.Complete, site.Rcc.RefitStateOf(Hood));
    Assert.Null(site.Cell(Side)!.PortFace);
    Assert.Equal("e", site.Cell(First)!.PortFace);

    site.Rcc.FromTreeAttributes(new TreeAttribute(), site.World.World);
    RefitCells.Lay(site.World.World, site.Block, At, null);
    Assert.Equal("e", site.Cell(Side)!.PortFace);
    Assert.Null(site.Cell(First));
    Assert.Null(site.Cell(Second));
  }

  // Fails when the neighbours of the machine or of a new cell without a port are not told of the last stage, or are told of an earlier one.
  [Fact]
  public void Last_stage_tells_the_neighbours_of_every_cell() {
    var site = new Site();
    site.Rcc.MarkRefit(Hood);
    site.Pay();
    site.World.Accessor.DidNotReceive().TriggerNeighbourBlockUpdate(At);
    site.World.Accessor.DidNotReceive().TriggerNeighbourBlockUpdate(Second);

    site.Pay();

    Assert.Null(site.Cell(Second)!.PortFace);
    site.World.Accessor.Received().TriggerNeighbourBlockUpdate(At);
    site.World.Accessor.Received().TriggerNeighbourBlockUpdate(Side);
    site.World.Accessor.Received().TriggerNeighbourBlockUpdate(Second);
  }

  // Fails when a cell the refit has just given up is not told, as when its one stage is taken back.
  [Fact]
  public void Cells_given_up_are_told_too() {
    var site = new Site();
    Assert.Null(site.Cell(First));

    RefitCells.Tell(site.World.World, site.Block, At);

    site.World.Accessor.Received().TriggerNeighbourBlockUpdate(First);
    site.World.Accessor.Received().TriggerNeighbourBlockUpdate(Second);
  }

  // Fails when the boxes of the refit's stage are not asked for who stands in them, or a stage is paid all the same.
  [Fact]
  public void Someone_in_the_way_of_a_new_cell_refuses_the_payment() {
    var site = new Site();
    BlockPos taken = First;
    site.World.World.GetIntersectingEntities(
        Arg.Any<BlockPos>(),
        Arg.Any<Cuboidf[]>(),
        Arg.Any<ActionConsumable<Vintagestory.API.Common.Entities.Entity>>()
      )
      .Returns(call =>
        call.ArgAt<BlockPos>(0).Equals(taken) ? [new EntityPlayer()] : []
      );
    site.Rcc.MarkRefit(Hood);

    site.Pay();

    Assert.Equal(ExRefitState.Marked, site.Rcc.RefitStateOf(Hood));
    Assert.Equal(4, site.Player.Hotbar[0].StackSize);
    Assert.Null(site.Cell(First));

    taken = Second;
    site.Pay();
    Assert.Equal(1, site.Rcc.RefitStagesBuilt(Hood));
    site.Pay();
    Assert.Equal(1, site.Rcc.RefitStagesBuilt(Hood));
  }

  // Fails when a named port stands open before the last stage, or never opens.
  [Fact]
  public void Named_port_of_a_standing_cell_opens_at_the_last_stage() {
    var site = new Site(opens: true);
    Assert.Null(site.Cell(Side)!.PortFace);
    site.Rcc.MarkRefit(Hood);
    site.Pay();
    Assert.Null(site.Cell(Side)!.PortFace);

    site.Pay();

    Assert.Equal("e", site.Cell(Side)!.PortFace);
  }

  // Fails when a refit's cells or the ports it names are read in the north frame on a turned machine.
  [Fact]
  public void Turned_machine_turns_the_refits_cells_and_ports() {
    var site = new Site(turn: 90);
    BlockPos side = At.AddCopy(0, 0, -1);
    Assert.Equal("n", site.Cell(side)!.PortFace);
    site.Rcc.MarkRefit(Hood);
    site.Pay();
    site.Pay();

    Assert.Null(site.Cell(side)!.PortFace);
    Assert.Equal("n", site.Cell(At.AddCopy(1, 0, 0))!.PortFace);
    Assert.NotNull(site.Cell(At.AddCopy(1, 1, 0)));
    Assert.Null(site.Cell(First));
  }

  // Fails when the cells are read after the machine's refits are gone, or a refit's own cell does not lead to it.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Break_in_the_world_clears_the_refits_cells_and_drops_its_parts(
    bool fromItsCell
  ) {
    var site = new Site();
    site.Rcc.MarkRefit(Hood);
    site.Pay();
    site.World.Drops.Clear();

    site.World.Accessor.BreakBlock(
      fromItsCell ? First : At,
      site.Player.Player
    );

    Assert.Equal(0, site.World.Accessor.GetBlock(At).Id);
    foreach (BlockPos cell in new[] { Side, First, Second })
      Assert.Equal(0, site.World.Accessor.GetBlock(cell).Id);
    Assert.Equal(
      2,
      Assert
        .Single(site.World.Drops, d => d.Collectible.Code.Path == "plate")
        .StackSize
    );
  }

  // Fails when the sweep takes a refit's cells for stray ones, or leaves their ports as an older save had them.
  [Fact]
  public void Refitted_machine_keeps_its_cells_and_ports_when_loaded() {
    var first = new Site();
    first.Rcc.MarkRefit(Hood);
    first.Pay();
    first.Pay();
    var tree = new TreeAttribute();
    first.Rcc.ToTreeAttributes(tree);
    var site = new Site(saved: tree);
    site.Cell(Side)!.PortFace = "e";
    site.Cell(First)!.PortFace = null;

    site.Load(At, Side, First, Second);

    Assert.Null(site.Cell(Side)!.PortFace);
    Assert.Equal("e", site.Cell(First)!.PortFace);
    Assert.Equal(At, site.Cell(Second)?.Principal);

    site.Rcc.FromTreeAttributes(new TreeAttribute(), site.World.World);
    site.Load(At, Side, First, Second);
    Assert.NotNull(site.Cell(Side));
    Assert.Null(site.Cell(First));
    Assert.Null(site.Cell(Second));
  }

  // Fails when the mark stops asking the cells, or the preview puts a taken cell with the free ones.
  [Fact]
  public void Mark_is_refused_and_its_cell_red_where_something_stands() {
    var site = new Site();
    Block rock = TestBlocks.Configure(new Block(), "test:rock", 742);
    rock.Replaceable = 0;
    site.World.Place(Second, rock);
    ExRefit hood = site.Rcc.Refits[0];

    Assert.Equal("exlib-refit-room", site.Rcc.MarkRefit(Hood).Code);
    Assert.Equal(ExRefitState.None, site.Rcc.RefitStateOf(Hood));
    Assert.Equal(
      "exlib-refit-room",
      RefitPreview.Refusal(site.Rcc, hood, site.Player.Player)
    );
    (IReadOnlyList<BlockPos> free, IReadOnlyList<BlockPos> taken) =
      RefitPreview.Cells(site.Rcc, hood);
    Assert.Equal([First], free);
    Assert.Equal([Second], taken);

    site.World.Accessor.SetBlock(0, Second);
    Assert.Null(site.Rcc.MarkRefit(Hood).Code);
    site.World.Place(Second, rock);
    Assert.Equal(
      "exlib-refit-room",
      RefitPreview.Refusal(site.Rcc, hood, site.Player.Player)
    );
  }

  // Fails when only the machine's own cell is asked, or the unmarking or the payment asks no claim.
  [Theory]
  [InlineData(0, 0, 0)]
  [InlineData(0, 1, 1)]
  public void Strangers_claim_on_any_cell_refuses_mark_unmark_and_payment(
    int x,
    int y,
    int z
  ) {
    var site = new Site();
    IPlayer player = site.Player.Player;
    ExRefit hood = site.Rcc.Refits[0];
    void Claim(EnumWorldAccessResponse answer) =>
      site
        .World.World.Claims.TestAccess(
          player,
          At.AddCopy(x, y, z),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(answer);

    Claim(EnumWorldAccessResponse.LandClaimed);
    Assert.Equal(
      "exlib-refit-claimed",
      site.Rcc.ClickDiagram(hood, player).Code
    );
    Assert.Equal(ExRefitState.None, site.Rcc.RefitStateOf(Hood));

    Claim(EnumWorldAccessResponse.Granted);
    Assert.Null(site.Rcc.MarkRefit(Hood, player).Code);
    Claim(EnumWorldAccessResponse.LandClaimed);
    Assert.Equal(
      "exlib-refit-claimed",
      site.Rcc.ClickDiagram(hood, player).Code
    );
    site.Pay();
    Assert.Equal(ExRefitState.Marked, site.Rcc.RefitStateOf(Hood));
    Assert.Equal(4, site.Player.Hotbar[0].Itemstack!.StackSize);
    Assert.Null(site.Cell(First));
    Assert.Null(site.Cell(Second));
  }

  // Fails when a missing cell of a begun refit is filled in another player's claim (mutant: Lay asks for no player).
  [Fact]
  public void A_missing_cell_in_a_strangers_claim_is_not_filled() {
    var site = new Site();
    IPlayer player = site.Player.Player;
    site.Rcc.MarkRefit(Hood);
    site.Pay();
    site.World.Accessor.SetBlock(0, Second);
    Assert.Null(site.Cell(Second));
    site.World.World.Claims.TestAccess(
        player,
        Second,
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);

    RefitCells.Lay(site.World.World, site.Block, At, player);
    Assert.Null(site.Cell(Second));

    RefitCells.Lay(site.World.World, site.Block, At, null);
    Assert.NotNull(site.Cell(Second));
  }

  // Fails when a filler cell is not led to its machine, or a refit begun is still shown.
  [Fact]
  public void Diagram_shows_the_refit_from_any_cell_until_a_stage_is_paid() {
    var site = new Site();
    Item diagram = site.World.RegisterItem("test:diagram");
    Item other = site.World.RegisterItem("test:other");
    ExRefit? Shown(Item held, BlockPos at) =>
      RefitPreview.At(site.World.World, held, at)?.Refit;

    Assert.Equal(Hood, Shown(diagram, At)?.Name);
    Assert.Equal(Hood, Shown(diagram, Side)?.Name);
    Assert.Null(Shown(other, At));
    Assert.Null(Shown(diagram, First));

    site.Rcc.MarkRefit(Hood);
    Assert.Equal(Hood, Shown(diagram, At)?.Name);
    site.Pay();
    Assert.Null(Shown(diagram, At));
  }
}
