using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The furnace doors' declared <c>open</c> and <c>closed</c> clip actions against their shipped shapes.
/// The animator finds a clip by the shape animation's <c>code</c>, never its <c>name</c>, so a clip
/// named by name never plays.
/// </summary>
public class ChargeDoorClipTests {
  private const float Dt = 1f / 60f;

  private static IEnumerable<ExBlockDef> AllDoors() =>
    [.. BlockChargeDoor.Definitions("iiex")];

  private static IEnumerable<ExBlockDef> SwingingDoors() =>
    [.. AllDoors(), .. BlockColdBlastTop.Definitions("iiex")];

  public static TheoryData<string> Swinging() {
    var data = new TheoryData<string>();
    foreach (ExBlockDef def in SwingingDoors())
      data.Add(TypeOf(def.ToJson()));
    return data;
  }

  public static TheoryData<string> Doors() {
    var data = new TheoryData<string>();
    foreach (ExBlockDef def in AllDoors())
      data.Add(TypeOf(def.ToJson()));
    return data;
  }

  private static string TypeOf(JObject json) =>
    (string)json["variantgroups"]![0]!["states"]![0]!;

  private static ExBlockDef DefOf(string type) =>
    SwingingDoors().Single(d => TypeOf(d.ToJson()) == type);

  private static JArray Anims(JObject json) {
    string shape = (string)
      ((JObject)json["shapebytype"]!).Properties().First().Value["base"]!;
    string file = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      shape.Split(':')[1] + ".json"
    );
    return (JArray)JObject.Parse(File.ReadAllText(file))["animations"]!;
  }

  private static JObject Declared(JObject json, string clip) =>
    ((JArray)json["attributes"]!["clipActions"]!)
      .OfType<JObject>()
      .SingleOrDefault(a => (string?)a["clip"] == clip)
    ?? throw new Xunit.Sdk.XunitException($"no clip action declares '{clip}'");

  private static JObject Pose(JArray anims, string clip, bool last) {
    JToken anim = anims.Single(a => (string?)a["code"] == clip);
    JArray frames = (JArray)anim["keyframes"]!;
    return (JObject)(last ? frames.Last! : frames.First!)["elements"]!;
  }

  /// <summary>Every door declares <c>open</c> and <c>closed</c> as play actions of one state bit, and
  /// the shape keys both by code, ending on Hold. Fails if the coke oven door's declaration is dropped.</summary>
  [Theory]
  [MemberData(nameof(Doors))]
  public void Each_door_declares_open_and_closed(string door) {
    JObject json = DefOf(door).ToJson();
    JArray anims = Anims(json);

    JObject open = Declared(json, "open");
    JObject closed = Declared(json, "closed");

    Assert.Equal("play", (string?)open["pose"]);
    Assert.Equal("play", (string?)closed["pose"]);
    Assert.Equal((string?)open["state"], (string?)closed["state"]);
    Assert.Equal(1f, (float)open["when"]!);
    Assert.Equal(0f, (float)closed["when"]!);
    Assert.Contains(
      "ClipActions",
      ((JArray)json["entityBehaviors"]!).Select(b => (string?)b["name"])
    );
    foreach (string clip in new[] { "open", "closed" }) {
      JToken anim = anims.Single(a => (string?)a["code"] == clip);
      Assert.Equal("Hold", (string?)anim["onAnimationEnd"]);
    }
  }

  /// <summary>The door leaves no pre-declaration attribute behind. Fails if a blocktype still carries
  /// <c>doorClips</c>.</summary>
  [Theory]
  [MemberData(nameof(Doors))]
  public void No_door_carries_the_old_clip_attribute(string door) {
    JObject json = DefOf(door).ToJson();

    Assert.Null(json["attributes"]!["doorClips"]);
  }

  /// <summary>Each clip starts where the other ends, so the door never jumps when it swings. Fails if the
  /// puddling door's <c>closed</c> clip starts from frame 0 of its own pose, not the open pose.</summary>
  [Theory]
  [MemberData(nameof(Swinging))]
  public void Closed_starts_at_the_open_pose(string door) {
    JArray anims = Anims(DefOf(door).ToJson());

    Assert.True(
      JToken.DeepEquals(
        Pose(anims, "closed", false),
        Pose(anims, "open", true)
      ),
      "closed does not start at the open pose"
    );
    Assert.True(
      JToken.DeepEquals(
        Pose(anims, "open", false),
        Pose(anims, "closed", true)
      ),
      "open does not start at the closed pose"
    );
  }

  private static float Frame(ClientTwin twin, string clip) =>
    twin.Animator!.GetAnimationState(clip)?.CurrentFrame ?? 0f;

  /// <summary>Toggling a door on its client plays the declared clip of the new state, from the first
  /// frame to the last. Fails if the toggle plays the old <c>open-main</c> name, which no shape codes.</summary>
  [Theory]
  [MemberData(nameof(Doors))]
  public void Toggle_plays_the_declared_clip(string door) {
    using var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    ExBlockDef def = DefOf(door);
    var variant = DefinitionCodes.Expand(def).First();
    Block block = world.DefineBlock(def, variant);
    var pos = new BlockPos(0, 64, 0);
    world.Accessor.SetBlock(block.Id, pos);
    ClientTwin twin = ClientTwin.Stand(world, world.GetBlockEntity(pos)!)[0];
    twin.Frames(Dt, 120);
    Assert.Equal(29f, Frame(twin, "closed"), 0.05f);

    ((BlockEntityChargeDoor)twin.Twin).ToggleMain();
    twin.Frames(Dt, 6);
    float rising = Frame(twin, "open");
    twin.Frames(Dt, 120);

    Assert.InRange(rising, 1f, 28f);
    Assert.Equal(29f, Frame(twin, "open"), 0.05f);
  }

  /// <summary>The puddling hearth draws on the motion layer and its shape keys the door's clips by code, ending on
  /// Hold. Fails if the block takes <c>ClipActions</c> again.</summary>
  [Fact]
  public void The_hearth_draws_its_doors_on_the_motion_layer() {
    JObject json = Hearth().ToJson();
    JArray anims = Anims(json);
    var behaviors = ((JArray)json["entityBehaviors"]!)
      .Select(b => (string?)b["name"])
      .ToList();

    Assert.Contains("Motion", behaviors);
    Assert.DoesNotContain("ClipActions", behaviors);
    foreach (string clip in new[] { "open", "closed", "open-small" }) {
      JToken anim = anims.Single(a => (string?)a["code"] == clip);
      Assert.Equal("Hold", (string?)anim["onAnimationEnd"]);
    }
  }

  private static ExBlockDef Hearth() =>
    BlockPuddlingHearth.Definitions("iiex").Single();

  // A world whose client draws on the motion layer, watched from beside the block at (0, 64, 0).
  internal static void Watch(TestWorld world) {
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    world.ClientTesselates = true;
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    // The motion renderer's opaque pass reads the camera and culls.
    IClientPlayer player = Substitute.For<IClientPlayer>();
    player.PlayerUID.Returns("watcher");
    player.Entity.Returns(
      new EntityPlayer { CameraPos = new Vec3d(0.5, 64.5, 0.5) }
    );
    world.ClientApi.World.Player.Returns(player);
    var culler = new FrustumCulling();
    double[] identity = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
    culler.CalcFrustumEquations(new BlockPos(0, 64, 0), identity, identity);
    world.ClientApi.Render.DefaultFrustumCuller.Returns(culler);
    world.ClientApi.Render.CurrentProjectionMatrix.Returns(new float[16]);
    world.ClientApi.Render.CurrentModelviewMatrix.Returns(new float[16]);
  }

  // A finished hearth with nothing in its bed and no fire, and its client twin.
  internal static (
    BlockEntityPuddlingFurnace Server,
    ClientTwin Twin
  ) ColdHearth(TestWorld world) {
    Watch(world);
    ExBlockDef def = Hearth();
    Block block = world.DefineBlock(def, DefinitionCodes.Expand(def).First());
    var pos = new BlockPos(0, 64, 0);
    world.Accessor.SetBlock(block.Id, pos);
    var furnace = (BlockEntityPuddlingFurnace)world.GetBlockEntity(pos)!;
    (
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          furnace.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!
    ).CurrentCompletedStage = PuddlingHearthLayout.StageElements.Length - 1;
    return (furnace, ClientTwin.Stand(world, furnace)[0]);
  }

  private static BEBehaviorMotion Layer(ClientTwin twin) =>
    twin.Twin.GetBehavior<BEBehaviorMotion>()!;

  private static float Shown(ClientTwin twin, string clip) =>
    Layer(twin).Motion?.Clips.FirstOrDefault(c => c.Clip == clip).Frame ?? 0f;

  private static IEnumerable<string> Drawn(ClientTwin twin) =>
    Layer(twin).Shown!.Parts.Select(p => p.Path);

  private static readonly string[] DoorLeaves =
  [
    "Stage9/Lever",
    "Stage10/Door",
    "Stage10/Door/SmallDoor",
    "Stage10/Chain",
    "Stage10/HandChain",
  ];

  /// <summary>The door lifts on a finished furnace that is cold and empty: the click's state reaches the client
  /// and the hearth plays <c>open</c> from the first frame to the last. Fails if the clip is skipped while the
  /// furnace is cold, or the door's parts are not handed to the layer.</summary>
  [Fact]
  public void Door_ClipOnColdFurnace() {
    using var world = new TestWorld();
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) = ColdHearth(world);
    Assert.True(furnace.IsConstructed);
    Assert.False(furnace.Hearth.HasBath);
    Assert.Equal(0, furnace.Hearth.PigCount);
    twin.Frames(Dt, 120);
    Assert.Equal(29f, Shown(twin, "closed"), 0.05f);
    Assert.Equal(DoorLeaves.Order(), Drawn(twin).Order());

    furnace.ToggleMain();
    Assert.True(twin.Sync());
    twin.Frames(Dt, 6);
    float rising = Shown(twin, "open");
    twin.Frames(Dt, 120);

    Assert.InRange(rising, 1f, 28f);
    Assert.Equal(29f, Shown(twin, "open"), 0.05f);
    Assert.Null(Layer(twin).Played("closed"));
  }

  /// <summary>The exchange that relights the door's glow keeps the running clip: the door goes on rising from
  /// where it was. Fails if the same-block exchange starts the clip over or snaps it to its end.</summary>
  [Fact]
  public void The_relight_exchange_keeps_the_door_rising() {
    using var world = new TestWorld();
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) = ColdHearth(world);
    twin.Frames(Dt, 120);

    furnace.ToggleMain();
    twin.Sync();
    twin.Frames(Dt, 6);
    twin.Twin.OnExchanged(twin.Twin.Block);
    twin.Frames(Dt, 2);

    Assert.InRange(Shown(twin, "open"), 3f, 20f);
  }

  /// <summary>A stroke the server counts reaches the client through the tree and starts its clip there, the rabble's
  /// <c>rabbling</c> and the paddle's <c>paddle</c>, and starts none before the sync. Fails if the stroke count or kind
  /// is left out of the synced state, or the client does not play the clip.</summary>
  [Theory]
  [InlineData(false, "rabbling")]
  [InlineData(true, "paddle")]
  public void A_server_stroke_starts_its_clip_on_the_client(
    bool drawingOut,
    string clip
  ) {
    using var world = new TestWorld();
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) = ColdHearth(world);
    twin.Frames(Dt, 120);
    twin.Sync();

    furnace.PlayWorkingStroke(drawingOut);
    twin.Frames(Dt, 6);
    Assert.Null(Layer(twin).Played(clip));
    Assert.True(twin.Sync());
    twin.Frames(Dt, 6);

    Assert.InRange(Shown(twin, clip), 1f, 28f);
    Assert.DoesNotContain("Tools/Rabble", Drawn(twin));
    Assert.DoesNotContain("Tools/Paddle", Drawn(twin));
  }

  /// <summary>A tree that carries no new stroke starts no clip: the door's toggle re-syncs the tree and the stroke
  /// is not replayed. Fails if the clip starts on every sync, not on the count moving.</summary>
  [Fact]
  public void A_sync_without_a_new_stroke_starts_no_clip() {
    using var world = new TestWorld();
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) = ColdHearth(world);
    furnace.PlayWorkingStroke(false);
    twin.Sync();
    twin.Frames(Dt, 200);
    Assert.Null(Layer(twin).Played("rabbling"));

    furnace.ToggleMain();
    Assert.True(twin.Sync());
    twin.Frames(Dt, 6);

    Assert.Null(Layer(twin).Played("rabbling"));
  }

  /// <summary>A bar held in the hole is drawn there and its clip loops past its own length: the clip starts over
  /// again and again, and the other bar is not drawn. Fails if the clip is left to end (no restart) or the held
  /// bar is left hidden.</summary>
  [Fact]
  public void The_held_rabble_loops_its_clip_in_the_hole() {
    const string clip = "rabbling";
    using var world = new TestWorld();
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) = ColdHearth(world);
    twin.Frames(Dt, 120);

    furnace.HoldWork(drawingOut: false);
    Assert.True(furnace.Working);
    Assert.True(twin.Sync());
    int restarts = 0;
    float last = 0f;
    for (int i = 0; i < 40; i++) {
      twin.Frames(Dt, 20);
      float now = Shown(twin, clip);
      if (now < last)
        restarts++;
      last = now;
    }

    Assert.True(restarts >= 5, restarts + " restarts in 40 samples");
    Assert.Contains("Tools/Rabble", Drawn(twin));
    Assert.DoesNotContain("Tools/Paddle", Drawn(twin));
  }

  /// <summary>The paddle's clip runs once for a draw and is not asked again while the server still holds it in the hole;
  /// the next draw runs it again. Fails if the paddle loops as the rabble does, or if the second draw plays nothing.</summary>
  [Fact]
  public void The_held_paddle_runs_its_clip_once_a_draw() {
    using var world = new TestWorld();
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) = ColdHearth(world);
    twin.Frames(Dt, 120);
    float At() {
      twin.Frames(Dt, 12);
      return Shown(twin, "paddle");
    }

    Assert.True(furnace.BeginDraw("one"));
    Assert.True(twin.Sync());
    Assert.InRange(At(), 1f, 58f);
    Assert.Contains("Tools/Paddle", Drawn(twin));
    twin.Frames(Dt, 300);
    Assert.Null(Layer(twin).Played("paddle"));
    Assert.Equal(0f, At());

    furnace.ReleaseWork();
    twin.Sync();
    Assert.True(furnace.BeginDraw("one"));
    Assert.True(twin.Sync());
    Assert.InRange(At(), 1f, 58f);
  }

  /// <summary>The ball's time is the drawn clip's: fails when the shape's paddle clip changes length and
  /// <see cref="BlockEntityPuddlingFurnace.PaddleClipFrames"/> does not.</summary>
  [Fact]
  public void The_paddle_clip_is_as_long_as_the_draw() {
    var shape = Newtonsoft.Json.Linq.JObject.Parse(
      System.IO.File.ReadAllText(
        System.IO.Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes/furnace/puddlinghearth.json"
        )
      )
    );
    int frames = (int)
      shape["animations"]!.Single(a => (string?)a["code"] == "paddle")[
        "quantityframes"
      ]!;

    Assert.Equal(BlockEntityPuddlingFurnace.PaddleClipFrames, frames);
    Assert.Equal(1311L, BlockEntityPuddlingFurnace.PaddleClipMs);
  }

  /// <summary>The bar leaves the hole when the hold is released: the sync carries it, the bar is no longer drawn
  /// and its clip is gone. Fails if the release leaves the state set, the bar drawn or the clip running.</summary>
  [Fact]
  public void A_released_bar_leaves_the_hole() {
    using var world = new TestWorld();
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) = ColdHearth(world);
    twin.Frames(Dt, 120);
    furnace.HoldWork(false);
    twin.Sync();
    twin.Frames(Dt, 30);

    furnace.ReleaseWork();
    Assert.False(furnace.Working);
    Assert.True(twin.Sync());
    Assert.DoesNotContain("Tools/Rabble", Drawn(twin));
    twin.Frames(Dt, 60);

    Assert.Null(Layer(twin).Played("rabbling"));
    Assert.DoesNotContain(Layer(twin).Motion!.Clips, c => c.Clip == "rabbling");
  }

  /// <summary>A stroke's start leaves the door and its pose alone while the held bar's clip comes in from the rest
  /// place. Fails if the work state starts the door's clip over, or the bar's clip waits for the work tick.</summary>
  [Fact]
  public void A_stroke_start_leaves_the_door_standing() {
    using var world = new TestWorld();
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) = ColdHearth(world);
    furnace.ToggleMain();
    twin.Sync();
    twin.Frames(Dt, 120);
    Assert.Equal(29f, Shown(twin, "open"), 0.05f);

    Assert.True(furnace.BeginDraw("one"));
    Assert.True(twin.Sync());

    Assert.Equal(29f, Shown(twin, "open"), 0.05f);
    Assert.Contains("Tools/Paddle", Drawn(twin));
    twin.Frames(Dt, 1);
    Assert.InRange(Shown(twin, "paddle"), 0.01f, 58f);

    furnace.ReleaseWork();
    Assert.True(twin.Sync());
    Assert.Equal(29f, Shown(twin, "open"), 0.05f);
  }

  /// <summary>A hold the server stops hearing of lapses on its own after <see cref="BlockEntityPuddlingFurnace.WorkGraceMs"/>,
  /// and one kept up by repeated holds does not. Fails if the expiry tick is dropped or ignores the refresh.</summary>
  [Fact]
  public void A_hold_nobody_keeps_up_lapses() {
    using var world = new TestWorld();
    (BlockEntityPuddlingFurnace furnace, ClientTwin _) = ColdHearth(world);
    furnace.HoldWork(false);

    for (int i = 0; i < 10; i++) {
      world.AdvanceBlockEntityTime(300);
      furnace.HoldWork(false);
    }
    Assert.True(furnace.Working);

    // The clock moves after the listeners of a step fire, so the lapse shows on the step after it.
    for (int i = 0; i < 4; i++)
      world.AdvanceBlockEntityTime(
        (int)BlockEntityPuddlingFurnace.WorkGraceMs / 2
      );
    Assert.False(furnace.Working);
  }
}
