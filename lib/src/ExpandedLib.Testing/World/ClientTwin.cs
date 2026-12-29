using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using NSubstitute.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.Common;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;

namespace ExpandedLib.Testing;

/// <summary>
/// A client-side twin of a server block entity, stood in a <see cref="TestWorld"/> so the block's own
/// client branch builds its animator and draws through the engine's animation code.
/// </summary>
/// <remarks>The twin is made of the server entity's class, reads the server's tree once, and is
/// initialised against <see cref="TestWorld.ClientApi"/>. Its client object cache, asset manager,
/// tesselator, renderer registry and tick listeners are fakes; the fake records what it is handed
/// and runs no game thread, so a renderer's main-thread start is queued and never runs. A delayed callback a
/// twin registers comes due with the world's <see cref="TestWorld.AdvanceBlockEntityTime(int)"/>. The first
/// shape a twin reads needs a game install; see <see cref="TestWorld.ClientApi"/>.</remarks>
public sealed class ClientTwin {
  private readonly TestWorld _world;

  internal ClientTwin(TestWorld world, BlockEntity server, BlockEntity twin) {
    _world = world;
    Server = server;
    Twin = twin;
  }

  internal TestWorld World => _world;

  /// <summary>The server entity this twin mirrors, as the server holds it.</summary>
  public BlockEntity Server { get; }

  /// <summary>The client-side instance, initialised against <see cref="TestWorld.ClientApi"/>.</summary>
  public BlockEntity Twin { get; }

  /// <summary>The animator the twin's <c>BEBehaviorAnimatable</c> holds, or null when the twin has no
  /// animatable behaviour or has not built its animator yet.</summary>
  public AnimatorBase? Animator =>
    Twin.GetBehavior<BEBehaviorAnimatable>()?.animUtil?.animator;

  /// <summary>Has the chunk take the twin's still body, gives the twin's motion parts to the client's motion renderer
  /// and runs that renderer's <see cref="EnumRenderStage.Before"/> stage.</summary>
  /// <returns>The twin's <see cref="BEBehaviorMotion"/>.</returns>
  /// <exception cref="InvalidOperationException">The twin has no <see cref="BEBehaviorMotion"/>.</exception>
  public BEBehaviorMotion DrawMotion() {
    BEBehaviorMotion motion =
      Twin.GetBehavior<BEBehaviorMotion>()
      ?? throw new InvalidOperationException(
        $"the twin at {Twin.Pos} has no BEBehaviorMotion"
      );
    motion.OnTesselation(
      Substitute.For<ITerrainMeshPool>(),
      _world.DrawTesselator
    );
    MotionRenderer
      .For(_world.ClientApi)
      .OnRenderFrame(0f, EnumRenderStage.Before);
    return motion;
  }

  /// <summary>Copies the server's tree onto the twin when the server marked its entity dirty since the
  /// last call; the mark is consumed either way.</summary>
  /// <returns>True when a tree was applied to the twin; false when the server marked nothing dirty.</returns>
  public bool Sync() {
    if (!_world.TakeServerDirty(Server.Pos))
      return false;
    var tree = new TreeAttribute();
    Server.ToTreeAttributes(tree);
    Twin.FromTreeAttributes(tree, _world.ClientApi.World);
    return true;
  }

  /// <summary>Advances the client frame clock <paramref name="n"/> frames of <paramref name="dt"/>
  /// seconds each: in every frame the captured client tick listeners whose interval has come due
  /// fire, each with the seconds since it last fired, then the captured renderers fire in stage order, within a stage by
  /// <see cref="IRenderer.RenderOrder"/> as the game orders them, and in registration order on a tie.</summary>
  /// <remarks>The clock belongs to the whole world, so the renderers and ticks of every twin stood in
  /// it advance together.</remarks>
  /// <param name="dt">Seconds per frame, above zero.</param>
  /// <param name="n">Number of frames, zero or more.</param>
  public void Frames(float dt, int n) => _world.StepClientFrames(dt, n);

  /// <summary>Makes a client twin of each server entity and initialises it against
  /// <see cref="TestWorld.ClientApi"/>.</summary>
  /// <remarks>Every twin is created and reads its server's tree before any is initialised, so an
  /// initialiser that reads a neighbour finds the neighbour's twin. Each entity's position must be
  /// placed in <paramref name="world"/> already, and each server entity initialised against
  /// <see cref="TestWorld.Api"/>.</remarks>
  /// <param name="world">The world the twins stand in.</param>
  /// <param name="servers">Server entities, one twin each, in the order returned.</param>
  /// <returns>One twin per server entity, in the order given.</returns>
  /// <exception cref="InvalidOperationException">The first shape read finds no game install.</exception>
  /// <exception cref="Exception">A twin's own <c>FromTreeAttributes</c> or <c>Initialize</c> throws; the
  /// twins already made are released, an exception from a release is dropped, and the initialiser's
  /// exception passes through unchanged.</exception>
  public static ClientTwin[] Stand(
    TestWorld world,
    params BlockEntity[] servers
  ) {
    BlockEntity[] twins = servers.Select(world.NewClientTwin).ToArray();
    try {
      world.InitializeClientTwins(twins);
    } catch {
      foreach (BlockEntity twin in twins)
        try {
          world.ReleaseClientTwin(twin);
        } catch { }
      throw;
    }
    return servers
      .Select((server, i) => new ClientTwin(world, server, twins[i]))
      .ToArray();
  }
}

public sealed partial class TestWorld {
  private sealed class ClientTick(
    Action<float> callback,
    int intervalMs,
    Action<Exception>? errorHandler,
    BlockEntity? owner,
    double startMs
  ) {
    public Action<float> Callback { get; } = callback;
    public int IntervalMs { get; } = intervalMs;
    public Action<Exception>? ErrorHandler { get; } = errorHandler;
    public BlockEntity? Owner { get; } = owner;
    public double LastMs { get; set; } = startMs;
  }

  private readonly Dictionary<string, object> _clientCache = new();
  private readonly Dictionary<BlockPos, BlockEntity> _clientTwins = new();
  private readonly ConditionalWeakTable<BlockEntity, BlockEntity> _twinServers =
    new();
  private readonly HashSet<BlockPos> _serverDirty = new();
  private readonly HashSet<BlockPos> _clientDirty = new();
  private readonly List<(
    EnumRenderStage Stage,
    IRenderer Renderer,
    BlockEntity? Owner
  )> _clientRenderers = new();
  private readonly Dictionary<long, ClientTick> _clientTicks = new();
  private double _clientClockMs;
  private BlockEntity? _initialising;
  private readonly List<Action> _mainThreadTasks = new();
  private readonly Dictionary<string, string> _clientAssetRoots = new();
  private readonly HashSet<string> _clientShapeDomains = new();
  private AssetManager? _clientShapes;
  private long _nextClientListenerId;
  private bool _clientModsStarted;

  /// <summary>Points the client twins' shapes of <paramref name="domain"/> at
  /// <paramref name="directory"/>, a folder laid out as a mod's <c>assets/&lt;domain&gt;</c> with
  /// a <c>shapes</c> folder beneath it.</summary>
  /// <remarks>A domain not named here reads <c>RepoPaths.Assets</c>, and <c>game</c> reads the install's
  /// survival tree. Named before the domain's shapes are first read: the directory is read once, on
  /// that first read. The domain's <c>config/handbook</c> json files answer
  /// <c>Assets.GetMany&lt;GuiHandbookTextPage&gt;</c>.</remarks>
  /// <param name="domain">The asset domain the shapes belong to, such as a mod id.</param>
  /// <param name="directory">The folder holding the domain's <c>shapes</c>, absolute.</param>
  /// <returns>This world.</returns>
  /// <exception cref="InvalidOperationException">The domain's shapes were already read.</exception>
  public TestWorld ClientAssets(string domain, string directory) {
    if (_clientShapeDomains.Contains(domain))
      throw new InvalidOperationException(
        $"The shapes of {domain} were already read; name the directory before the first read."
      );
    _clientAssetRoots[domain] = directory;
    _beyondSweep ??= $"client assets of {domain}";
    return this;
  }

  internal BlockEntity NewClientTwin(BlockEntity server) {
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);
    return NewClientTwin(server, tree);
  }

  internal BlockEntity NewClientTwin(BlockEntity server, ITreeAttribute tree) {
    BlockEntity twin = NewBlockEntityLike(server, server.Block);
    twin.Pos = server.Pos.Copy();
    twin.Block = server.Block;
    twin.FromTreeAttributes(tree, ClientApi.World);
    _twinServers.Add(twin, server);
    return twin;
  }

  internal void InitializeClientTwins(IReadOnlyList<BlockEntity> twins) {
    if (!_clientModsStarted) {
      _clientModsStarted = true;
      TestModLoader clientMods = StartClientMods(ClientApi);
      ClientApi.ModLoader.Returns(clientMods);
    }
    foreach (BlockEntity twin in twins)
      _clientTwins[twin.Pos] = twin;
    foreach (BlockEntity twin in twins) {
      twin.Api = ClientApi;
      _initialising = twin;
      try {
        twin.Initialize(ClientApi);
      } finally {
        _initialising = null;
      }
    }
  }

  internal void ReleaseClientTwin(BlockEntity twin) {
    try {
      if (twin.Api != null)
        twin.OnBlockRemoved();
    } finally {
      if (
        _clientTwins.TryGetValue(twin.Pos, out BlockEntity? held)
        && ReferenceEquals(held, twin)
      )
        _clientTwins.Remove(twin.Pos);
      _clientRenderers.RemoveAll(r => ReferenceEquals(r.Owner, twin));
      foreach (
        long id in _clientTicks
          .Where(t => ReferenceEquals(t.Value.Owner, twin))
          .Select(t => t.Key)
          .ToList()
      )
        _clientTicks.Remove(id);
    }
  }

  /// <summary>The twin standing at <paramref name="pos"/>. One whose server entity was replaced or
  /// is gone is released, as the game unloads it, and null is returned.</summary>
  internal BlockEntity? StandingTwin(BlockPos pos) {
    if (ClientTwinAt(pos) is not { } twin)
      return null;
    if (ServerStands(twin))
      return twin;
    ReleaseClientTwin(twin);
    return null;
  }

  private bool ServerStands(BlockEntity twin) =>
    !_twinServers.TryGetValue(twin, out BlockEntity? server)
    || ReferenceEquals(server, GetBlockEntity(twin.Pos));

  internal bool TakeServerDirty(BlockPos pos) => _serverDirty.Remove(pos);

  internal bool ClientMarkedDirty(BlockPos pos) => _clientDirty.Contains(pos);

  internal int QueuedMainThreadTasks => _mainThreadTasks.Count;

  internal int ClientRendererCount => _clientRenderers.Count;

  internal int ClientTickCount => _clientTicks.Count;

  internal void StepClientFrames(float dt, int n, BlockEntity? only = null) {
    BlockEntity? outer = _initialising;
    if (only != null)
      _initialising = only;
    try {
      for (int i = 0; i < n; i++) {
        _clientClockMs += dt * 1000.0;
        foreach (
          ClientTick tick in _clientTicks
            .Values.Where(t => only == null || ReferenceEquals(t.Owner, only))
            .ToList()
        ) {
          if (_clientClockMs - tick.LastMs < tick.IntervalMs)
            continue;
          float elapsed = (float)((_clientClockMs - tick.LastMs) / 1000.0);
          tick.LastMs = _clientClockMs;
          try {
            tick.Callback(elapsed);
          } catch (Exception e) when (tick.ErrorHandler != null) {
            tick.ErrorHandler(e);
          }
        }
        foreach (
          (EnumRenderStage stage, IRenderer renderer, _) in _clientRenderers
            .Where(r =>
              FiresOnClient(r.Renderer)
              && (only == null || ReferenceEquals(r.Owner, only))
            )
            .Where(r => HasView(r.Stage, r.Renderer))
            .OrderBy(r => r.Stage)
            .ThenBy(r => r.Renderer.RenderOrder)
            .ToList()
        )
          renderer.OnRenderFrame(dt, stage);
      }
    } finally {
      _initialising = outer;
    }
  }

  /// <summary>Advances the client frame clock one frame of <paramref name="dt"/> seconds for
  /// <paramref name="twin"/> alone: its due tick listeners fire, then in stage order, within a stage by
  /// <see cref="IRenderer.RenderOrder"/> and in registration order on a tie, the renderers it registered that
  /// are itself, one of its behaviours or fire under <see cref="StepClientFrames"/>, beside those of the
  /// latter kind no twin registered.</summary>
  internal void StepTwinFrame(BlockEntity twin, float dt) {
    BlockEntity? outer = _initialising;
    _initialising = twin;
    try {
      _clientClockMs += dt * 1000.0;
      foreach (
        ClientTick tick in _clientTicks
          .Values.Where(t => ReferenceEquals(t.Owner, twin))
          .ToList()
      ) {
        if (_clientClockMs - tick.LastMs < tick.IntervalMs)
          continue;
        float elapsed = (float)((_clientClockMs - tick.LastMs) / 1000.0);
        tick.LastMs = _clientClockMs;
        try {
          tick.Callback(elapsed);
        } catch (Exception e) when (tick.ErrorHandler != null) {
          tick.ErrorHandler(e);
        }
      }
      foreach (
        (EnumRenderStage stage, IRenderer renderer, _) in _clientRenderers
          .Where(r =>
            r.Owner == null
              ? FiresOnClient(r.Renderer)
              : ReferenceEquals(r.Owner, twin)
                && (
                  FiresOnClient(r.Renderer)
                  || ReferenceEquals(r.Renderer, twin)
                  || twin.Behaviors.Any(b => ReferenceEquals(b, r.Renderer))
                )
          )
          .Where(r => HasView(r.Stage, r.Renderer))
          .OrderBy(r => r.Stage)
          .ThenBy(r => r.Renderer.RenderOrder)
          .ToList()
      )
        renderer.OnRenderFrame(dt, stage);
    } finally {
      _initialising = outer;
    }
  }

  // Motion parts are drawn from the player's camera; a client without one only steps them.
  private bool HasView(EnumRenderStage stage, IRenderer renderer) =>
    renderer is not MotionRenderer
    || stage == EnumRenderStage.Before
    || ClientApi.World.Player?.Entity != null
      && ClientApi.Render.DefaultFrustumCuller != null;

  private static bool FiresOnClient(IRenderer renderer) =>
    renderer is AnimationUtil
    || (renderer.GetType().Namespace ?? "").StartsWith(
      "ExpandedLib",
      StringComparison.Ordinal
    );

  private IBlockAccessor BuildClientAccessor() {
    var a = Made<IBlockAccessor>();
    StubBlockReads(a);
    a.GetBlockEntity(Arg.Any<BlockPos>())
      .Returns(ci => ReadTwin(ci.ArgAt<BlockPos>(0)));
    Handled(a, new TypedBlockEntityCallHandler(ReadTwin));
    a.When(x => x.MarkBlockEntityDirty(Arg.Any<BlockPos>()))
      .Do(ci => _clientDirty.Add(ci.ArgAt<BlockPos>(0)));
    a.When(x => x.MarkBlockDirty(Arg.Any<BlockPos>()))
      .Do(ci => MarkRedraw(ci.ArgAt<BlockPos>(0)));
    return a;
  }

  // What client code reads: a twin not yet released after its server entity went is no longer there.
  private BlockEntity? ReadTwin(BlockPos pos) =>
    ClientTwinAt(pos) is { } twin && ServerStands(twin) ? twin : null;

  private BlockEntity? ClientTwinAt(BlockPos pos) =>
    _clientTwins.TryGetValue(pos, out BlockEntity? twin) ? twin : null;

  private void WireClientFake(ICoreClientAPI api) {
    var coreApi = (ICoreAPI)api;

    api.ObjectCache.Returns(_clientCache);
    coreApi.ObjectCache.Returns(_clientCache);

    var assets = Made<IAssetManager>();
    assets
      .TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>())
      .Returns(ci => ClientShape(ci.Arg<AssetLocation>(), ci.Arg<bool>()));
    assets
      .Get<Shape>(Arg.Any<AssetLocation>())
      .Returns(ci =>
        ClientTesselates
          ? ClientShape(ci.Arg<AssetLocation>(), true)?.ToObject<Shape>()
          : null
      );
    assets
      .GetMany<GuiHandbookTextPage>(
        Arg.Any<Vintagestory.API.Common.ILogger>(),
        Arg.Any<string>(),
        Arg.Any<string>()
      )
      .Returns(ci => ClientTextPages(ci.ArgAt<string>(1), ci.ArgAt<string>(2)));
    api.Assets.Returns(assets);
    coreApi.Assets.Returns(assets);

    // The registry the world's blocks load with, whichever side built it.
    api.ClassRegistry.Returns(_ => Api.ClassRegistry);
    api.World.ClassRegistry.Returns(_ => Api.ClassRegistry);
    // No land claims, as on the server's world.
    api.World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(true);

    var input = Made<IInputAPI>();
    input.HotKeys.Returns(ClientHotKeys());
    api.Input.Returns(input);

    // A minimal mesh: the twin's renderer takes it, and nothing draws it.
    var tesselator = Made<ITesselatorAPI>();
    tesselator
      .When(x =>
        x.TesselateShape(
          Arg.Any<TesselationMetaData>(),
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>()
        )
      )
      .Do(ci => ci[2] = new MeshData());
    api.Tesselator.Returns(_ => ClientTesselates ? DrawTesselator : tesselator);

    var plainAtlas = Made<IBlockTextureAtlasAPI>();
    var drawAtlas = Made<IBlockTextureAtlasAPI>();
    TextureAtlasPosition standIn = new DrawTextures()["atlas"];
    drawAtlas.Size.Returns(new DrawTextures().AtlasSize);
    drawAtlas.UnknownTexturePosition.Returns(standIn);
    drawAtlas[Arg.Any<AssetLocation>()]
      .Returns(ci => {
        DrawTesselator.Textures.Record(ci.Arg<AssetLocation>().ToShortString());
        return standIn;
      });
    drawAtlas
      .GetOrInsertTexture(
        Arg.Any<AssetLocation>(),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<CreateTextureDelegate>(),
        Arg.Any<float>()
      )
      .Returns(ci => {
        ci[1] = 0;
        ci[2] = standIn;
        return true;
      });
    api.BlockTextureAtlas.Returns(_ =>
      ClientTesselates ? drawAtlas : plainAtlas
    );

    api.Render.UploadMesh(Arg.Any<MeshData>())
      .Returns(_ => Substitute.For<MeshRef>());
    api.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));

    var events = Made<IClientEventAPI>();
    api.Event.Returns(events);
    coreApi.Event.Returns(events);
    WireRecipeMatching(events);
    events
      .When(x =>
        x.RegisterRenderer(
          Arg.Any<IRenderer>(),
          Arg.Any<EnumRenderStage>(),
          Arg.Any<string>()
        )
      )
      .Do(ci =>
        _clientRenderers.Add(
          (
            ci.ArgAt<EnumRenderStage>(1),
            ci.ArgAt<IRenderer>(0),
            // One per client, so it outlives the twin that happened to make it.
            ci.ArgAt<string>(2)
              is "exlibmotion"
                or "exlibmprunangles"
              ? null
              : _initialising
          )
        )
      );
    events
      .When(x =>
        x.UnregisterRenderer(Arg.Any<IRenderer>(), Arg.Any<EnumRenderStage>())
      )
      .Do(ci =>
        _clientRenderers.RemoveAll(r => r.Renderer == ci.ArgAt<IRenderer>(0))
      );
    events
      .When(x => x.EnqueueMainThreadTask(Arg.Any<Action>(), Arg.Any<string>()))
      .Do(ci => _mainThreadTasks.Add(ci.Arg<Action>()));
    events
      .RegisterGameTickListener(
        Arg.Any<Action<float>>(),
        Arg.Any<BlockPos>(),
        Arg.Any<Action<Exception>>(),
        Arg.Any<int>(),
        Arg.Any<int>()
      )
      .Returns(ci =>
        AddClientTick(
          ci.Arg<Action<float>>(),
          ci.ArgAt<int>(3),
          ci.Arg<Action<Exception>>()
        )
      );
    events
      .RegisterGameTickListener(
        Arg.Any<Action<IWorldAccessor, BlockPos, float>>(),
        Arg.Any<BlockPos>(),
        Arg.Any<Action<Exception>>(),
        Arg.Any<int>(),
        Arg.Any<int>()
      )
      .Returns(ci => {
        var callback = ci.Arg<Action<IWorldAccessor, BlockPos, float>>();
        BlockPos pos = ci.Arg<BlockPos>();
        return AddClientTick(
          dt => callback(ClientApi.World, pos, dt),
          ci.ArgAt<int>(3),
          ci.Arg<Action<Exception>>()
        );
      });
    events
      .RegisterGameTickListener(
        Arg.Any<Action<float>>(),
        Arg.Any<int>(),
        Arg.Any<int>()
      )
      .Returns(ci =>
        AddClientTick(ci.Arg<Action<float>>(), ci.ArgAt<int>(1), null)
      );
    events
      .When(x => x.UnregisterGameTickListener(Arg.Any<long>()))
      .Do(ci => _clientTicks.Remove(ci.Arg<long>()));
    // Due on the sim clock the server's callbacks use, which ElapsedMilliseconds reads on both sides.
    events
      .RegisterCallback(Arg.Any<Action<float>>(), Arg.Any<int>())
      .Returns(ci => AddCallback(ci.Arg<Action<float>>(), ci.ArgAt<int>(1)));
    events
      .When(x => x.UnregisterCallback(Arg.Any<long>()))
      .Do(ci => RemoveCallback(ci.Arg<long>()));
  }

  private TestModLoader StartClientMods(ICoreClientAPI api) {
    TestModLoader loader = Mods.CopyMods();
    var power = new MechanicalPowerMod();
    loader.Register(power);
    loader.Register(new BlockNetworkModSystem());
    foreach (
      RecipeRegistrySystem recipes in Mods.Systems.OfType<RecipeRegistrySystem>()
    )
      loader.Register(recipes);
    power.Start(api);
    var reinforcement = new ModSystemBlockReinforcement();
    loader.Register(reinforcement);
    reinforcement.Start(api);
    _clientRenderers.RemoveAll(r => ReferenceEquals(r.Renderer, power));
    return loader;
  }

  private long AddClientTick(
    Action<float> callback,
    int intervalMs,
    Action<Exception>? errorHandler
  ) {
    long id = ++_nextClientListenerId;
    _clientTicks[id] = new ClientTick(
      callback,
      intervalMs,
      errorHandler,
      _initialising,
      _clientClockMs
    );
    return id;
  }

  /// <summary>The modifier hotkeys a block's interaction help names, each on its left key:
  /// <c>sneak</c> and <c>shift</c> on Shift, <c>ctrl</c> on Ctrl.</summary>
  private static Vintagestory.API.Datastructures.OrderedDictionary<
    string,
    HotKey
  > ClientHotKeys() {
    var keys = new Vintagestory.API.Datastructures.OrderedDictionary<
      string,
      HotKey
    >();
    foreach (
      (string code, GlKeys key) in new[]
      {
        ("sneak", GlKeys.LShift),
        ("shift", GlKeys.LShift),
        ("ctrl", GlKeys.LControl),
      }
    )
      keys[code] = new HotKey {
        Code = code,
        CurrentMapping = new KeyCombination { KeyCode = (int)key },
        DefaultMapping = new KeyCombination { KeyCode = (int)key },
      };
    return keys;
  }

  private IAsset? ClientShape(AssetLocation location, bool load) {
    _clientShapes ??= NewClientShapeManager();
    if (_clientShapeDomains.Add(location.Domain))
      LoadClientShapes(_clientShapes, location.Domain);
    return _clientShapes.TryGet(location, load);
  }

  // The json files under pathBegins of the domain's asset folder, or of every domain named with
  // ClientAssets when domain is null, each read as a text page.
  private Dictionary<AssetLocation, GuiHandbookTextPage> ClientTextPages(
    string pathBegins,
    string? domain
  ) {
    var pages = new Dictionary<AssetLocation, GuiHandbookTextPage>();
    foreach (
      string name in domain != null
        ? [domain]
        : (IEnumerable<string>)_clientAssetRoots.Keys
    ) {
      string folder = Path.Combine(ClientAssetRoot(name), pathBegins);
      if (!Directory.Exists(folder))
        continue;
      foreach (
        string file in FixedOrder.Files(
          folder,
          "*.json",
          SearchOption.AllDirectories
        )
      ) {
        string relative = Path.GetRelativePath(ClientAssetRoot(name), file)
          .Replace('\\', '/');
        pages[new AssetLocation(name, relative)] = JObject
          .Parse(File.ReadAllText(file))
          .ToObject<GuiHandbookTextPage>()!;
      }
    }
    return pages;
  }

  private AssetManager NewClientShapeManager() {
    var mgr = new AssetManager(
      Path.Combine(GameInstall(), "assets"),
      EnumAppSide.Client
    );
    mgr.InitAndLoadBaseAssets(QuietLogger);
    FixedOrder.Sort(mgr);
    // The manager refuses lookups until every asset is marked loaded, as the game marks them.
    ReflectionHelpers.SetField(mgr, "allAssetsLoaded", true);
    return mgr;
  }

  private void LoadClientShapes(AssetManager mgr, string domain) {
    foreach (
      IAsset asset in FixedOrder.Assets(
        new PathOrigin(domain, ClientAssetRoot(domain)),
        AssetCategory.shapes,
        load: true
      )
    )
      mgr.Add(asset.Location, asset);
  }

  private string ClientAssetRoot(string domain) {
    if (_clientAssetRoots.TryGetValue(domain, out string? root))
      return root;
    if (domain != GlobalConstants.DefaultDomain)
      return RepoPaths.Assets(domain);
    return Path.Combine(GameInstall(), "assets", "survival");
  }

  private static string GameInstall() =>
    VsAssemblyResolver.InstallPath
    ?? throw new InvalidOperationException(
      "No game install found - set the game's env var or provision .game/<slug>."
    );
}
