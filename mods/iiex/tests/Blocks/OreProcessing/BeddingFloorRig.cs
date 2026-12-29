using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.BlockStructures.OreProcessing.BlockEntities;
using IronIndustryExpanded.BlockStructures.OreProcessing.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Tests;

/// <summary>A placed bedding floor with its fillers in a test world, and the players that work it.</summary>
internal sealed class BeddingFloorRig {
  public static readonly BlockPos At = new(64, 110, 64);

  public static readonly string[] Sides = ["n", "e", "s", "w"];

  /// <summary>Vanilla gravel's resistance.</summary>
  public const float GravelResistance = 2.4f;

  /// <summary>The structure filler's resistance, the scale the engine counts down from on a filler cell.</summary>
  public const float FillerResistance = 45f;

  public const float GravelSpeed = 3f;
  public const float PickaxeSpeed = 1.5f;

  public readonly TestWorld World;
  public readonly BlockBeddingFloor Block;
  public readonly BlockEntityBeddingFloor Be;
  public readonly Item Ore;
  public readonly Item Lime;
  public readonly Item Burden;
  public readonly Item Shovel;
  public readonly Item Pickaxe;

  /// <summary>Every authored cell, the principal's (0, 0) included.</summary>
  public static IEnumerable<(int Cx, int Cz)> Cells() =>
    from cx in Enumerable.Range(-1, 3)
    from cz in Enumerable.Range(-2, 4)
    select (cx, cz);

  /// <param name="side">The side variant.</param>
  /// <param name="stage">The completed construction stage: 1 is built, 0 leaves the bed control hidden.</param>
  /// <param name="client">Whether the world answers as the client.</param>
  /// <param name="timber">Whether the floor is the timber def rather than the brick one.</param>
  public BeddingFloorRig(
    string side = "n",
    int stage = 1,
    bool client = false,
    bool timber = false
  ) {
    World = new TestWorld();
    EnumAppSide appSide = client ? EnumAppSide.Client : EnumAppSide.Server;
    World.World.Side.Returns(appSide);
    World.Api.Side.Returns(appSide);
    World.World.Rand.Returns(new System.Random(0));
    World
      .Api.Assets.Exists(Arg.Any<AssetLocation>())
      .Returns(ci => !ci.Arg<AssetLocation>().Path.Contains("missing"));
    Burden = World.RegisterItem("iiex:burden");
    Ore = World.RegisterItem("game:crushed-iron");
    Lime = World.RegisterItem("iiex:crushed-limestone");
    Shovel = World.RegisterItem("game:shovel-iron");
    Shovel.Tool = EnumTool.Shovel;
    Shovel.Durability = 100;
    Shovel.DamagedBy = [EnumItemDamageSource.BlockBreaking];
    Shovel.MiningSpeed = new Dictionary<EnumBlockMaterial, float> {
      [EnumBlockMaterial.Gravel] = GravelSpeed,
    };
    Pickaxe = World.RegisterItem("game:pickaxe-iron");
    Pickaxe.Tool = EnumTool.Pickaxe;
    Pickaxe.Durability = 100;
    Pickaxe.MiningSpeed = new Dictionary<EnumBlockMaterial, float> {
      [EnumBlockMaterial.Ceramic] = PickaxeSpeed,
    };

    Block = TestBlocks.Configure(
      new BlockBeddingFloor(),
      "iiex:ore-beddingfloor-red-" + side,
      141,
      ("brick", "red"),
      ("side", side)
    );
    JObject def = BlockBeddingFloor
      .Definitions("iiex")
      .ElementAt(timber ? 1 : 0)
      .SoundsFromMaterial()
      .ToJson();
    Block.Attributes = new JsonObject(def["attributes"]!);
    Block.EntityClass = "iiex.BlockEntityBeddingFloor";
    Block.BlockMaterial = timber
      ? EnumBlockMaterial.Wood
      : EnumBlockMaterial.Ceramic;
    Block.Resistance = (float)def["resistance"]!;
    Block.Sounds = def["sounds"]!.ToObject<BlockSounds>();
    ReflectionHelpers.SetField(Block, "api", World.Api);

    Be = new BlockEntityBeddingFloor { Pos = At.Copy(), Block = Block };
    World.Place(At, Block, Be);
    World.Initialize(Be);
    Build(Be, stage);

    var filler = TestBlocks.Configure(
      new BlockStructureFiller(),
      "exlib:structurefiller",
      81
    );
    ReflectionHelpers.SetField(filler, "api", World.Api);
    filler.BlockMaterial = EnumBlockMaterial.Metal;
    filler.Resistance = FillerResistance;
    var gravel = TestBlocks.Configure(new Block(), "game:gravel-granite", 150);
    gravel.BlockMaterial = EnumBlockMaterial.Gravel;
    gravel.Resistance = GravelResistance;
    World.Place(new BlockPos(200, 50, 200), gravel);
    foreach (
      FillerCell cell in StructureFillers.FootprintCells(
        Block,
        At,
        Block.StructureAngle
      )
    ) {
      var fillerBe = new BlockEntityStructureFiller {
        Pos = cell.Pos.Copy(),
        Principal = At.Copy(),
      };
      World.Place(cell.Pos, filler, fillerBe);
      World.Attach(fillerBe);
    }
  }

  /// <summary>Gives <paramref name="be"/> two construction stages with the first
  /// <paramref name="completed"/> + 1 built, as the construction behaviour answers control states.</summary>
  public static void Build(BlockEntityBeddingFloor be, int completed) {
    var rcc = new ExRightClickConstructable(be) { EntityDrawsShape = true };
    ReflectionHelpers.SetField(
      rcc,
      "rcc",
      new ExRightClickConstruction {
        Stages =
        [
          new ExConstructionStage { AddElements = ["Floor"] },
          new ExConstructionStage { AddElements = ["BackWall"] },
        ],
        CurrentCompletedStage = completed,
      }
    );
    ReflectionHelpers.SetField(rcc, "Api", be.Api);
    be.Behaviors.Add(rcc);
  }

  /// <summary>The world position of the authored cell (<paramref name="cx"/>, <paramref name="cz"/>).</summary>
  public BlockPos Cell(int cx, int cz) =>
    ExOrientation.GlobalPos(At, cx, 0, cz, Block.StructureAngle);

  /// <summary>Right-clicks the authored cell with a selection carrying <paramref name="boxId"/>.</summary>
  public bool Click(
    int cx,
    int cz,
    IPlayer player,
    string? boxId = BlockBeddingFloor.BedControl
  ) {
    BlockPos pos = Cell(cx, cz);
    Block under = World.GetBlock(pos);
    return under.OnBlockInteractStart(
      World.World,
      player,
      new BlockSelection {
        Position = pos,
        Face = BlockFacing.UP,
        SelectionBoxId = boxId,
      }
    );
  }

  /// <summary>Breaks the cell as the engine does, with <paramref name="player"/>.</summary>
  public void Break(int cx, int cz, IPlayer player) =>
    World.World.BlockAccessor.BreakBlock(Cell(cx, cz), player);

  /// <summary>Breaks the cell as the game's break path does for a held stack: the collectible's own
  /// break, which charges its wear.</summary>
  public void BreakWith(int cx, int cz, Hands hands) =>
    hands.Held.Itemstack.Collectible.OnBlockBrokenWith(
      World.World,
      hands.Player.Entity,
      hands.Held,
      new BlockSelection { Position = Cell(cx, cz) }
    );

  /// <summary>Mines the cell as the client's break loop does: the struck block's resistance counts down
  /// through <c>OnGettingBroken</c> in 40 ms steps with the world's clock running, until it reaches zero
  /// or <paramref name="limit"/> passes.</summary>
  /// <returns>The seconds the countdown took.</returns>
  public float Mine(int cx, int cz, Hands hands, float limit = 120f) {
    const float Step = 0.04f;
    BlockPos pos = Cell(cx, cz);
    var selection = new BlockSelection {
      Position = pos,
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };
    hands.Player.CurrentBlockSelection.Returns(selection);
    Block struck = World.GetBlock(pos);
    float remaining = struck.Resistance;
    float seconds = 0f;
    for (int counter = 0; remaining > 0f && seconds < limit; counter++) {
      World.World.ElapsedMilliseconds.Returns((long)(seconds * 1000f));
      remaining = struck.OnGettingBroken(
        hands.Player,
        selection,
        hands.Held,
        remaining,
        Step,
        counter
      );
      seconds += Step;
    }
    return seconds;
  }

  /// <summary>The sounds played at a world so far, in order.</summary>
  public IEnumerable<SoundAttributes> Sounds() =>
    World
      .World.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "PlaySoundAt")
      .Select(c => c.GetArguments()[0])
      .OfType<SoundAttributes>();

  public Hands Player(
    Item? held,
    int count = 1,
    bool ctrl = false,
    Vec3d? hit = null,
    BlockPos? struck = null,
    bool shift = false
  ) {
    DummySlot slot =
      held == null
        ? new DummySlot()
        : new DummySlot(new ItemStack(held, count));
    var offered = new List<ItemStack>();
    var errors = new List<(string Code, object[] Args)>();

    var player = Substitute.For<IServerPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.Controls.CtrlKey = ctrl;
    entity.Controls.ShiftKey = shift;
    entity.WatchedAttributes.SetString("playerUID", "test");
    entity.World = World.World;
    World.World.PlayerByUid("test").Returns(player);
    player.Entity.Returns(entity);
    if (hit != null)
      player.CurrentBlockSelection.Returns(
        new BlockSelection { Position = struck ?? At, HitPosition = hit }
      );

    var inventory = Substitute.For<IPlayerInventoryManager>();
    inventory.ActiveHotbarSlot.Returns(slot);
    inventory
      .TryGiveItemstack(Arg.Any<ItemStack>())
      .Returns(ci => {
        offered.Add(ci.Arg<ItemStack>().Clone());
        ci.Arg<ItemStack>().StackSize = 0;
        return true;
      });
    player.InventoryManager.Returns(inventory);
    player
      .When(p =>
        p.SendIngameError(
          Arg.Any<string>(),
          Arg.Any<string>(),
          Arg.Any<object[]>()
        )
      )
      .Do(ci => errors.Add((ci.ArgAt<string>(0), ci.ArgAt<object[]>(2))));
    return new Hands(player, slot, offered, errors);
  }

  /// <summary>A lay of the ore or lime a bed takes, straight into the entity.</summary>
  /// <summary>Registers an item of the lump bed's kind with a texture whose PNG the assets hold.</summary>
  public Item Stock(string code, string texture = "item/stock") =>
    Textured(World.RegisterItem(code), texture);

  /// <summary>Gives <paramref name="item"/> one texture; a path with <c>missing</c> in it is one the assets lack.</summary>
  public static Item Textured(Item item, string texture = "item/stock") {
    item.Textures = new Dictionary<string, CompositeTexture> {
      ["all"] = new CompositeTexture(new AssetLocation("game", texture)),
    };
    return item;
  }

  public void Lay(Item item, int count) =>
    Be.TryLay(new DummySlot(new ItemStack(item, count)), wholeStack: true);

  /// <summary>The player, the slot they hold, what the machine handed back and the error codes it sent.</summary>
  internal sealed record Hands(
    IServerPlayer Player,
    DummySlot Held,
    List<ItemStack> Offered,
    List<(string Code, object[] Args)> Errors
  );
}
