using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Crucible;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>A lit bed glows with its chamber, and fuel going into a bed makes the coal sound.</summary>
public class FireboxLitDrawTests {
  private static readonly BlockPos Anchor = new(0, 16, 0);

  private static (TestWorld World, BEBehaviorFuelBed Bed, ItemStack Coke) Bed() {
    var world = new TestWorld();
    var be = new BlockEntityFirebox();
    world.Attach(be);
    var bed = new BEBehaviorFuelBed(be);
    be.Behaviors.Add(bed);
    bed.Initialize(world.Api, new JsonObject(new JObject()));
    world.Place(
      Anchor,
      TestBlocks.Configure(new Block(), "iiex:furnace-firebox-tier1-n", 900),
      be
    );
    return (world, bed, new ItemStack(world.RegisterItem("game:coke"), 12));
  }

  private static int HeardCharcoal(TestWorld world) =>
    world
      .World.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == "PlaySoundAt"
        && c.GetArguments()[0] is AssetLocation sound
        && sound == BEBehaviorFuelBed.FuelSound
      );

  // The twins of a furnace and the bed cell that stands under it, drawing from the repository's shape.
  private static (ClientTwin Furnace, ClientTwin Cell) Twins(
    StructureRig rig,
    BlockEntityFireboxFurnace furnace,
    BlockEntity cell,
    ExBlockDef def,
    string shape
  ) {
    cell.Block.Attributes = new JsonObject(
      new JObject { ["heatGlow"] = def.ToJson()["attributes"]!["heatGlow"]! }
    );
    cell.Block.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:furnace/" + shape),
    };
    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<JsonSerializerSettings>())
      .Returns(_ =>
        JsonConvert.DeserializeObject<Shape>(
          File.ReadAllText(
            Path.Combine(
              RepoPaths.Assets("iiex"),
              "shapes",
              "furnace",
              shape + ".json"
            )
          )
        )!
      );
    rig.World.ClientApi.Assets.TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>())
      .Returns(asset);
    rig.World.Attach(cell);
    GiveTwinItsBeds(rig.World, cell);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 900f);
    ClientTwin[] twins = ClientTwin.Stand(rig.World, furnace, cell);
    return (twins[0], twins[1]);
  }

  // The twin world builds an entity without behaviours unless its block's class names a factory.
  private static void GiveTwinItsBeds(TestWorld world, BlockEntity cell) {
    cell.Block.EntityClass = "test-bed-cell";
    world.RegisterBlockEntityFactory(
      cell.Block.EntityClass,
      () => {
        var twin = (BlockEntity)Activator.CreateInstance(cell.GetType())!;
        foreach (BlockEntityBehavior held in cell.Behaviors) {
          BEBehaviorFuelBed bed =
            held is BEBehaviorSecondFuelBed
              ? new BEBehaviorSecondFuelBed(twin)
              : new BEBehaviorFuelBed(twin);
          var properties = new JObject();
          if (held is BEBehaviorSecondFuelBed)
            properties["capacity"] = BlockPuddlingFirebox.FireplaceCapacity;
          bed.properties = new JsonObject(properties);
          twin.Behaviors.Add(bed);
        }
        return twin;
      }
    );
  }

  private static (ClientTwin Furnace, ClientTwin Cell) Crucible(bool lit) {
    var furnace = new BlockEntityCrucibleFurnace();
    StructureRig rig = Stand(
      furnace,
      BlockCrucibleFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-cruciblecore-tier1",
      "north"
    );
    SeatCrucibleHearth(rig, furnace, unitsPerCell: 12, lit: lit);
    BlockEntity cell = rig.World.Api.World.BlockAccessor.GetBlockEntity(
      furnace.FireboxCells.Single()
    )!;
    return Twins(
      rig,
      furnace,
      cell,
      BlockCrucibleHearth.Definitions("iiex").Single(),
      "cruciblehearth"
    );
  }

  private static (ClientTwin Furnace, ClientTwin Cell) Puddling(bool lit) {
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-puddlinghearth",
      "north"
    );
    LoadFireboxes(rig, furnace, 12, lit: lit);
    BlockEntity cell = rig.World.Api.World.BlockAccessor.GetBlockEntity(
      rig.Cells.Single(c =>
        c.Wanted.StartsWith("iiex:furnace-puddlingfirebox")
      ).Pos
    )!;
    return Twins(
      rig,
      furnace,
      cell,
      BlockPuddlingFirebox.Definitions("iiex").Single(),
      "puddlingfirebox"
    );
  }

  private static string KeyOf(BlockEntity cell) =>
    cell is BlockEntityFirebox firebox
      ? firebox.MeshKey
      : ((BlockEntityPuddlingFirebox)cell).MeshKey;

  // Fails when the bed reads no heat from its furnace, or lit is left out of HeatOf.
  [Theory]
  [InlineData("crucible")]
  [InlineData("puddling")]
  public void A_bed_s_mesh_key_differs_when_it_is_lit(string furnace) {
    var (_, unlit) = furnace == "crucible" ? Crucible(false) : Puddling(false);
    var (_, lit) = furnace == "crucible" ? Crucible(true) : Puddling(true);

    Assert.NotEqual(KeyOf(unlit.Twin), KeyOf(lit.Twin));
  }

  // Fails when a bed lit in a cold chamber is drawn at the chamber's heat, black (mutant: HeatOf of BlockEntityFirebox or
  // of BlockEntityPuddlingFirebox gives InternalTemperature), or an unlit bed glows.
  [Theory]
  [InlineData("crucible")]
  [InlineData("puddling")]
  public void A_bed_lit_in_a_cold_chamber_shows_embers(string furnace) {
    float? Drawn(bool lit) {
      var (chamber, cell) =
        furnace == "crucible" ? Crucible(lit) : Puddling(lit);
      ReflectionHelpers.SetProperty(chamber.Twin, "_internalTemp", 20f);
      return ((IGlowsWithHeat)cell.Twin).HeatOf("Coke/Course1");
    }

    Assert.Null(Drawn(false));
    Assert.True(
      Drawn(true) is { } heat && HeatGlow.Embers(HeatGlow.Band(heat))
    );
  }

  // Fails when the drawn fuel glows less than the game's ember block, 160 (mutant: HeatShape.Glow gives a face glow 0).
  [Theory]
  [InlineData(900f, 187)]
  [InlineData(1400f, 255)]
  public void A_lit_firebox_s_fuel_glows_as_embers(float temp, int glow) {
    var (chamber, cell) = Puddling(true);
    ReflectionHelpers.SetProperty(chamber.Twin, "_internalTemp", temp);
    cell.Frames(1f, 2);

    var heat = (HeatShape)ReflectionHelpers.GetField(cell.Twin, "_renderHeat")!;
    var shape = (Shape)ReflectionHelpers.Invoke(cell.Twin, "DrawnShape")!;
    ShapeElementFace[] coal =
    [
      .. heat.Heated(shape)
        .Elements.Single(e => e.Name == BlockPuddlingFirebox.BedElement)
        .Children.Where(c => c.Name.StartsWith("Coke"))
        .SelectMany(c => c.FacesResolved)
        .OfType<ShapeElementFace>(),
    ];

    Assert.NotEmpty(coal);
    Assert.All(coal, f => Assert.Equal(glow, f.Glow));
    Assert.All(coal, f => Assert.StartsWith("heat~ember~", f.Texture));
  }

  private static byte Light(TestWorld world, BlockEntity part, BlockPos cell) =>
    new BlockPuddlingFirebox().GetFillerLightHsv(
      world.Accessor,
      part.Pos,
      cell,
      null
    )[2];

  // Fails when the burning firebox is dark, lights by one level at every heat, lights another cell than the firing
  // hole's or relights within a step (mutants: GlowLightLevel 0; the temperature fixed; the GlowCell test dropped).
  [Fact]
  public void A_burning_firebox_lights_its_firing_hole_by_its_heat() {
    var (chamber, twin) = Puddling(true);
    var fire = (BlockEntityPuddlingFirebox)twin.Server;
    var world = (TestWorld)ReflectionHelpers.GetField(twin, "_world")!;
    BlockPos hole = fire.GlowCell;
    Assert.Equal(Turned(fire, BlockPuddlingFirebox.FireplaceCell), hole);
    byte At(float temp) {
      ReflectionHelpers.SetProperty(chamber.Server, "_internalTemp", temp);
      ReflectionHelpers.Invoke(fire, "FollowGlow");
      return Light(world, fire, hole);
    }

    Assert.Equal(8, At(900f));
    Assert.Equal(0, Light(world, fire, fire.Pos));
    Assert.Equal(0, Light(world, fire, hole.UpCopy()));
    Assert.Equal(12, At(1400f));

    world.Accessor.ClearReceivedCalls();
    Assert.Equal(12, At(1420f));
    world.Accessor.DidNotReceive().ExchangeBlock(Arg.Any<int>(), hole);
  }

  private static BlockPos Turned(BlockEntityPuddlingFirebox fire, Vec3i cell) =>
    ExpandedLib.Helpers.ExOrientation.GlobalPos(
      fire.Pos,
      cell.X,
      cell.Y,
      cell.Z,
      (fire.Block as BlockPuddlingFirebox)?.StructureAngle ?? 0
    );

  // Fails when a fire gone out or a broken part leaves the firing hole lit (mutants: BedLit dropped from
  // GlowLightLevel; the GlowRelight.Clear call of BlockEntityPuddlingFirebox.OnBlockRemoved removed).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_firebox_gone_out_or_broken_is_dark(bool broken) {
    var (_, twin) = Puddling(true);
    var fire = (BlockEntityPuddlingFirebox)twin.Server;
    var world = (TestWorld)ReflectionHelpers.GetField(twin, "_world")!;
    ReflectionHelpers.Invoke(fire, "FollowGlow");
    Assert.Equal(8, fire.LitGlow);
    world.Accessor.ClearReceivedCalls();

    if (broken)
      fire.OnBlockRemoved();
    else {
      foreach (
        BEBehaviorFuelBed bed in fire.Behaviors.OfType<BEBehaviorFuelBed>()
      )
        ReflectionHelpers.Invoke(bed, "SetLit", false);
      ReflectionHelpers.Invoke(fire, "FollowGlow");
      world.AdvanceHours(GlowHold.Hours * 1.1);
      ReflectionHelpers.Invoke(fire, "FollowGlow");
    }

    Assert.Equal(0, fire.LitGlow);
    GlowRelightTests.ReceivedRemoval(world.Accessor, 8, fire.GlowCell);
  }

  // Fails when the client does not take the light from the server (mutant: the glow left out of the tree).
  [Fact]
  public void A_burning_firebox_s_light_reaches_the_client() {
    var (_, twin) = Puddling(true);
    ReflectionHelpers.Invoke(twin.Server, "FollowGlow");

    twin.Sync();

    Assert.Equal(8, ((BlockEntityPuddlingFirebox)twin.Twin).LitGlow);
  }

  // Fails when no client tick follows the chamber (mutant: the listener not registered, or FollowHeat empty).
  [Theory]
  [InlineData("crucible")]
  [InlineData("puddling")]
  public void A_lit_bed_is_redrawn_as_its_chamber_heats_with_no_sync(
    string furnace
  ) {
    var (chamber, cell) =
      furnace == "crucible" ? Crucible(true) : Puddling(true);
    string at900 = KeyOf(cell.Twin);

    ReflectionHelpers.SetProperty(chamber.Twin, "_internalTemp", 1300f);
    cell.Frames(1f, 2);

    Assert.NotEqual(at900, KeyOf(cell.Twin));
  }

  // Fails when a bed block leaves its coke group undeclared or declares it as a surface.
  [Theory]
  [InlineData("firebox")]
  [InlineData("puddlingfirebox")]
  [InlineData("cruciblehearth")]
  public void A_bed_block_declares_its_coke_as_fuel(string block) {
    ExBlockDef def = (
      block switch {
        "firebox" => BlockFirebox.Definitions("iiex"),
        "puddlingfirebox" => BlockPuddlingFirebox.Definitions("iiex"),
        _ => BlockCrucibleHearth.Definitions("iiex"),
      }
    ).Single();

    Assert.Equal(
      "fuel",
      (string?)
        def.ToJson()["attributes"]!["heatGlow"]!["groups"]!["Coke"]!["as"]
    );
  }

  private static int Redraws(TestWorld world) =>
    world
      .ClientApi.World.BlockAccessor.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "MarkBlockDirty");

  private static TreeAttribute BedTree(int units, bool lit) {
    var tree = new TreeAttribute();
    tree.SetInt("fireboxUnits", units);
    tree.SetBool("fireboxLit", lit);
    tree.SetString("fireboxFuel", "game:coke");
    return tree;
  }

  // Fails when a sync redraws although the bed's courses and look stand (mutant: the key guard dropped from
  // FromTreeAttributes), and when a grown bed is not redrawn (mutant: Redraw returns before MarkBlockDirty).
  [Fact]
  public void A_firebox_sync_redraws_only_when_its_look_changed() {
    var (world, bed, _) = Bed();
    var be = (BlockEntityFirebox)bed.Blockentity;
    be.Api = world.ClientApi;
    be.FromTreeAttributes(BedTree(2, false), world.World);
    world.ClientApi.World.BlockAccessor.ClearReceivedCalls();

    for (int i = 0; i < 20; i++)
      be.FromTreeAttributes(BedTree(2 + (i % 2), false), world.World);
    Assert.Equal(0, Redraws(world));

    be.FromTreeAttributes(BedTree(12, false), world.World);
    Assert.Equal(1, Redraws(world));
  }

  // Fails when the puddling part redraws on every sync (mutant: the key guard dropped from FromTreeAttributes), and
  // when a grown bed is not redrawn (mutant: Redraw returns before MarkBlockDirty).
  [Fact]
  public void A_puddling_firebox_sync_redraws_only_when_its_look_changed() {
    var be = new BlockEntityPuddlingFirebox();
    var world = new TestWorld();
    world.Attach(be);
    var grate = new BEBehaviorFuelBed(be);
    be.Behaviors.Add(grate);
    grate.Initialize(world.Api, new JsonObject(new JObject()));
    world.Place(
      Anchor,
      TestBlocks.Configure(new Block(), "iiex:furnace-puddlingfirebox-n", 901),
      be
    );
    world.RegisterItem("game:coke");
    be.Api = world.ClientApi;
    be.FromTreeAttributes(BedTree(2, false), world.World);
    world.ClientApi.World.BlockAccessor.ClearReceivedCalls();

    for (int i = 0; i < 20; i++)
      be.FromTreeAttributes(BedTree(2 + (i % 2), false), world.World);
    Assert.Equal(0, Redraws(world));

    be.FromTreeAttributes(BedTree(12, false), world.World);
    Assert.Equal(1, Redraws(world));
  }

  // Fails when a bed leaves its fuel's texture.
  [Theory]
  [InlineData("game:coke", "coke")]
  [InlineData("game:charcoal", "charcoal")]
  [InlineData(null, "coke")]
  public void A_bed_wears_its_fuel_s_texture(string? fuel, string expected) =>
    Assert.Equal(expected, BlockFirebox.TextureKeyOf(fuel));

  // Fails when the bed plays no sound on charging, or plays another.
  [Fact]
  public void Charging_a_bed_plays_the_coal_sound() {
    var (world, bed, coke) = Bed();

    bed.TryAdd(coke, 12);

    Assert.Equal(1, HeardCharcoal(world));
  }

  // Fails when the furnace's ignition leaves its beds unlit.
  [Fact]
  public void Igniting_the_furnace_lights_its_beds() {
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-puddlinghearth",
      "north"
    );
    LoadFireboxes(rig, furnace, 12, lit: false);
    BlockEntityPuddlingFirebox part =
      rig.World.Api.World.BlockAccessor.GetBlockEntity<BlockEntityPuddlingFirebox>(
        rig.Cells.Single(c =>
          c.Wanted.StartsWith("iiex:furnace-puddlingfirebox")
        ).Pos
      )!;
    Assert.False(part.Grate!.Lit);

    Assert.True(furnace.TryIgnite());

    Assert.True(part.Grate.Lit);
  }
}
