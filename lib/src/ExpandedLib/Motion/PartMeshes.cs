using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Util;

namespace ExpandedLib.Motion;

/// <summary>The meshes of every machine of a client, each shape cut into a still body and its moving parts and held
/// once for all blocks that draw it alike. An element moves when a clip of the shape keys it or the spec names it as
/// sourced.</summary>
/// <remarks>Used from the main thread; only <see cref="PartMeshLease.Dispose"/> may be called from another, and the
/// workers of <see cref="Bake"/> run here only to cut. A lease
/// lives as long as its block entity: dispose it from both <c>OnBlockRemoved</c> and
/// <c>OnBlockUnloaded</c>.</remarks>
internal sealed class PartMeshes {
  private const string CacheKey = "exlib-part-meshes";

  private const int StillBody = -1;

  // Parts of worker cuts uploaded at one frame.
  private const int UploadsPerFrame = 2;

  private static readonly ShapeElementFace[] NoFaces = new ShapeElementFace[6];

  private readonly ICoreClientAPI _capi;
  private readonly Dictionary<string, PartMeshSet> _sets = [];

  // Keys being cut on a worker, with who waits for each.
  private readonly Dictionary<string, List<Baking>> _baking = [];

  // Shapes being parsed for those, so two cuts of one file parse it once.
  private readonly Dictionary<AssetLocation, Lazy<Shape?>> _parsing = [];

  // Cuts handed back and not wholly uploaded, first come first.
  private readonly Queue<Uploading> _uploading = new();
  private bool _scheduled;
  private bool _left;

  private PartMeshes(ICoreClientAPI capi) {
    _capi = capi;
    capi.Event.LeaveWorld += Leave;
    if (capi.ObjectCache.ContainsKey(StructureStanding.TestWorldKey)) {
      Run = job => job();
      Post = job => job();
      NextFrame = job => job();
    } else {
      Run = job => TyronThreadPool.QueueTask(job, CacheKey);
      Post = job => capi.Event.EnqueueMainThreadTask(job, CacheKey);
      NextFrame = job => {
        MotionRenderer frames = MotionRenderer.For(capi);
        void Once(float dt) {
          frames.Stepped -= Once;
          job();
        }
        frames.Stepped += Once;
      };
    }
  }

  /// <summary>Starts a cut on a worker; in a test world it runs where it is called.</summary>
  internal Action<Action> Run { get; set; }

  /// <summary>Hands a finished cut back to the main thread.</summary>
  internal Action<Action> Post { get; set; }

  /// <summary>Runs a job at the next drawn frame; in a test world it runs where it is called.</summary>
  internal Action<Action> NextFrame { get; set; }

  /// <summary>The meshes of <paramref name="capi"/>'s world.</summary>
  internal static PartMeshes Of(ICoreClientAPI capi) =>
    ObjectCacheUtil.GetOrCreate(capi, CacheKey, () => new PartMeshes(capi));

  /// <summary>Sets held by at least one lease.</summary>
  internal int Count => _sets.Count;

  /// <summary>Whether the meshes of <paramref name="spec"/> are held, so that <see cref="Acquire(PartMeshSpec)"/>
  /// builds nothing.</summary>
  internal bool Holds(PartMeshSpec spec) => _sets.ContainsKey(spec.Key);

  /// <summary>Parses, clones and tesselates the meshes of <paramref name="spec"/> on a worker and uploads them on the
  /// main thread, a few parts a drawn frame.</summary>
  /// <param name="spec">What to make. Its <see cref="PartMeshSpec.Textures"/> must be null: a machine's own texture
  /// source may only be asked on the main thread.</param>
  /// <param name="done">Called once on the main thread, or at once when the meshes are already held: true when they
  /// are held, to be taken with <see cref="Acquire(PartMeshSpec)"/> inside the call, or they are freed after it;
  /// false when they could not be made, from an absent shape or a failed cut. Never called after the handle is
  /// disposed or the world is left.</param>
  /// <returns>Dispose it to stop waiting. Meshes nobody waits for are not uploaded.</returns>
  internal IDisposable Bake(PartMeshSpec spec, Action<bool> done) {
    var waiter = new Baking(done);
    string key = spec.Key;
    if (_sets.ContainsKey(key)) {
      done(true);
      return waiter;
    }
    if (_baking.TryGetValue(key, out List<Baking>? waiting)) {
      waiting.Add(waiter);
      return waiter;
    }
    _baking[key] = [waiter];
    AssetLocation path = ExMeshCache.ShapePathOf(spec.Block);
    Lazy<Shape?> source = Source(path);
    ITexPositionSource textures = _capi.Tesselator.GetTextureSource(spec.Block);
    Run(() => {
      Cut? cut = null;
      try {
        if (source.Value is { } shape)
          cut = Slice(spec, shape.Clone(), textures);
      } catch (Exception e) {
        _capi.Logger.Error(
          "Meshes of block {0} not made off the main thread: {1}",
          spec.Block.Code,
          e
        );
      }
      Post(() => Finish(key, path, source, cut));
    });
    return waiter;
  }

  // The asset's bytes are read here, on the main thread, so the load only looks them up and parses.
  private Lazy<Shape?> Source(AssetLocation path) {
    if (ExMeshCache.PeekShape(_capi, path) is { } shared)
      return new Lazy<Shape?>(shared);
    if (!_parsing.TryGetValue(path, out Lazy<Shape?>? source)) {
      _capi.Assets.TryGet(path);
      _parsing[path] = source = new Lazy<Shape?>(() =>
        ExMeshCache.LoadShape(_capi, path)
      );
    }
    return source;
  }

  private void Finish(
    string key,
    AssetLocation path,
    Lazy<Shape?> source,
    Cut? cut
  ) {
    _parsing.Remove(path);
    if (!_baking.TryGetValue(key, out List<Baking>? waiting) || _left)
      return;
    if (cut != null)
      ExMeshCache.KeepShape(_capi, path, source.Value!);
    if (cut == null || _sets.ContainsKey(key) || !Wanted(waiting)) {
      Answer(key);
      return;
    }
    _uploading.Enqueue(new Uploading(key, cut, []));
    Schedule();
  }

  private static bool Wanted(List<Baking> waiting) =>
    waiting.Exists(w => !w.Cancelled);

  private void Schedule() {
    if (_scheduled)
      return;
    _scheduled = true;
    NextFrame(Pump);
  }

  private void Pump() {
    _scheduled = false;
    int room = UploadsPerFrame;
    while (!_left && _uploading.TryPeek(out Uploading? next)) {
      // Nobody waits any more, or an Acquire has built the set meanwhile.
      bool wanted = !_sets.ContainsKey(next.Key) && Wanted(_baking[next.Key]);
      while (wanted && room > 0 && next.Parts.Count < next.Cut.Parts.Count) {
        next.Parts.Add(Upload(next.Cut.Parts[next.Parts.Count]));
        room--;
      }
      if (wanted && next.Parts.Count < next.Cut.Parts.Count)
        break;
      _uploading.Dequeue();
      if (wanted)
        _sets[next.Key] = new(next.Key, next.Cut.Body, [.. next.Parts]);
      else
        next.Dispose();
      Answer(next.Key);
    }
    if (!_left && _uploading.Count > 0)
      Schedule();
  }

  private void Answer(string key) {
    if (!_baking.Remove(key, out List<Baking>? waiting))
      return;
    bool made = _sets.ContainsKey(key);
    foreach (Baking waiter in waiting)
      waiter.Done(made);
    if (_sets.TryGetValue(key, out PartMeshSet? set) && set.Users == 0)
      Free(set);
  }

  private void Leave() {
    _left = true;
    foreach (Uploading waiting in _uploading)
      waiting.Dispose();
    _uploading.Clear();
  }

  private sealed record Uploading(string Key, Cut Cut, List<MeshPart> Parts)
    : IDisposable {
    public void Dispose() {
      foreach (MeshPart part in Parts)
        part.Ref.Dispose();
    }
  }

  private sealed class Baking(Action<bool> done) : IDisposable {
    private Action<bool>? _done = done;

    internal bool Cancelled => _done == null;

    internal void Done(bool made) => _done?.Invoke(made);

    public void Dispose() => _done = null;
  }

  /// <summary>Takes a hold on the meshes of <paramref name="spec"/>, cut and uploaded when nobody holds them
  /// yet.</summary>
  /// <remarks>A machine that changes what it draws takes the new hold before it disposes the old one, so an
  /// unchanged key is not built again.</remarks>
  /// <returns>The hold, to be disposed by the caller; null, with an error in the log, when the block's shape is
  /// absent.</returns>
  internal PartMeshLease? Acquire(PartMeshSpec spec) => Acquire(spec, spec.Key);

  private PartMeshLease? Acquire(PartMeshSpec spec, string key) {
    if (!_sets.TryGetValue(key, out PartMeshSet? set)) {
      set = Build(spec, key);
      if (set == null)
        return null;
      _sets[key] = set;
    }
    set.Users++;
    return new PartMeshLease(this, set);
  }

  /// <summary>Counts one lease off <paramref name="set"/>; called by the lease alone.</summary>
  internal void Release(PartMeshSet set) {
    if (Environment.CurrentManagedThreadId == RuntimeEnv.MainThreadId)
      CountOff(set);
    else
      _capi.Event.EnqueueMainThreadTask(() => CountOff(set), CacheKey);
  }

  private void CountOff(PartMeshSet set) {
    if (--set.Users <= 0)
      Free(set);
  }

  private void Free(PartMeshSet set) {
    _sets.Remove(set.Key);
    foreach (MeshPart part in set.Parts)
      part.Ref.Dispose();
  }

  /// <summary>Makes the meshes of every construction stage ahead of the click that shows it, and holds them. A stage
  /// wearing the block's textures is made by <see cref="Bake"/>, one wearing the machine's own on the main thread;
  /// when the shape is absent nothing is made.</summary>
  /// <param name="spec">What the machine draws; its <see cref="PartMeshSpec.Elements"/> are replaced by each
  /// stage's.</param>
  /// <param name="stages">The stages of the block's construction.</param>
  /// <param name="compose">The machine's refinement of a stage's elements, asked as each stage is built; null for
  /// none. With it the warm waits while a <see cref="Bake"/> is parsing the block's shape.</param>
  /// <param name="perTick">Stages built at each tick, 40 ms apart; less than 1 is read as 1. One already held by
  /// anybody costs no tick.</param>
  /// <param name="textures">Asked as each stage is built, in place of the spec's
  /// <see cref="PartMeshSpec.Textures"/>; null keeps the spec's.</param>
  /// <param name="refitted">Every stage built, for each point of a refit to warm after the stages; null for none.</param>
  /// <returns>Dispose it with the machine's own lease: it stops the warm and gives up the stages held.</returns>
  internal IDisposable Warm(
    PartMeshSpec spec,
    ExConstructionStage[] stages,
    System.Func<string[]?, string[]?>? compose = null,
    int perTick = 1,
    System.Func<MotionTextures?>? textures = null,
    IEnumerable<ExConstructionStage[]>? refitted = null
  ) {
    var held = new List<PartMeshLease>();
    var bakes = new List<IDisposable>();
    var builds = new Queue<System.Func<bool>>();
    var seen = new HashSet<string>();
    AssetLocation path = ExMeshCache.ShapePathOf(spec.Block);
    foreach (
      string[]? elements in MeshWarm.StageElements(stages, null, refitted)
    ) {
      builds.Enqueue(() => {
        PartMeshSpec stage = spec with {
          Elements = compose == null ? elements : compose(elements),
        };
        if (!seen.Add(stage.Key))
          return false;
        PartMeshSpec worn = textures is null
          ? stage
          : stage with {
            Textures = textures(),
          };
        string key = worn.Key;
        bool made = _sets.ContainsKey(key);
        void Hold() {
          if (Acquire(worn, key) is { } lease)
            held.Add(lease);
        }
        if (!made && worn.Textures is null) {
          bakes.Add(
            Bake(
              worn,
              baked => {
                if (baked)
                  Hold();
              }
            )
          );
          return true;
        }
        if (!made && ExMeshCache.SharedShape(_capi, path) == null)
          return false;
        Hold();
        return !made;
      });
    }
    return new StageHold(
      new MeshWarm(
        _capi,
        builds,
        perTick,
        compose == null ? null : () => !_parsing.ContainsKey(path)
      ),
      bakes,
      held
    );
  }

  private sealed class StageHold(
    MeshWarm warm,
    List<IDisposable> bakes,
    List<PartMeshLease> held
  ) : IDisposable {
    public void Dispose() {
      warm.Dispose();
      foreach (IDisposable bake in bakes)
        bake.Dispose();
      foreach (PartMeshLease lease in held)
        lease.Dispose();
    }
  }

  #region Cutting

  /// <summary>An element with the faces it draws and the part that carries it, or
  /// <see cref="StillBody"/>.</summary>
  private readonly record struct Carried(
    ShapeElement Element,
    ShapeElementFace[] Faces,
    int Part
  );

  private sealed record Cut(
    MeshData Body,
    List<(string Name, string Path, MeshData Mesh)> Parts
  );

  private PartMeshSet? Build(PartMeshSpec spec, string key) {
    AssetLocation path = ExMeshCache.ShapePathOf(spec.Block);
    Shape? shape = ExMeshCache.SharedShape(_capi, path)?.Clone();
    if (shape == null) {
      _capi.Logger.Error(
        "Shape for block {0} not found or errored, was supposed to be at {1}. The block draws nothing.",
        spec.Block.Code,
        path
      );
      return null;
    }
    ITexPositionSource textures =
      spec.Textures?.Source() ?? _capi.Tesselator.GetTextureSource(spec.Block);
    Cut cut = Slice(spec, shape, textures);
    return new(key, cut.Body, [.. cut.Parts.Select(Upload)]);
  }

  // Runs on either thread and changes the shape it is given.
  private Cut Slice(
    PartMeshSpec spec,
    Shape shape,
    ITexPositionSource textures,
    bool cut = true
  ) {
    foreach (string name in spec.Hidden)
      shape.RemoveElementByName(name);

    HashSet<ShapeElement> moving = cut ? Moving(shape, spec.Sourced) : [];
    var paths = new List<(string Name, string Path)>();
    var carried = new List<Carried>();
    Carry(shape.Elements, "", StillBody, moving, paths, carried);

    MeshData body = Tesselate(spec, shape, textures, carried, StillBody);
    var parts = new List<(string Name, string Path, MeshData Mesh)>();
    for (int part = 0; part < paths.Count; part++) {
      MeshData mesh = Tesselate(spec, shape, textures, carried, part);
      if (mesh.VerticesCount > 0)
        parts.Add((paths[part].Name, paths[part].Path, mesh));
    }
    return new Cut(body, parts);
  }

  /// <summary>The whole of <paramref name="shape"/> as one mesh, in the block's cell, in blocks, facing north.</summary>
  /// <param name="spec">What is drawn; its <see cref="PartMeshSpec.Sourced"/> and textures are not read.</param>
  /// <param name="shape">The shape, which is changed.</param>
  /// <param name="textures">The textures drawn with.</param>
  /// <param name="rest">Where the moving parts stand; null leaves them where the shape places them.</param>
  internal MeshData Whole(
    PartMeshSpec spec,
    Shape shape,
    ITexPositionSource textures,
    IRestPose? rest
  ) {
    if (rest == null)
      return Slice(spec, shape, textures, false).Body;
    IReadOnlyList<LayoutMovingPart> moving = MovingBoxes.Of(spec.Block);
    ShapeMotion motion = ShapeMotion.From(shape);
    MotionState state = MovingBoxes.Compose(
      moving,
      new MotionState([
        .. rest.RestClips.Select(clip => new MotionClip(
          clip,
          Math.Max(motion.Frames(clip) - 1, 0)
        )),
      ]),
      part => rest.RestValue(part.Value!)
    );
    Cut cut = Slice(
      spec with {
        Sourced = [.. state.Offsets.Select(o => o.Element)],
      },
      shape,
      textures
    );
    foreach ((_, string path, MeshData part) in cut.Parts) {
      Matrix4x4 pose = motion.Pose(state, path);
      part.MatrixTransform([
        pose.M11,
        pose.M12,
        pose.M13,
        0f,
        pose.M21,
        pose.M22,
        pose.M23,
        0f,
        pose.M31,
        pose.M32,
        pose.M33,
        0f,
        pose.M41 / 16f,
        pose.M42 / 16f,
        pose.M43 / 16f,
        1f,
      ]);
      cut.Body.AddMeshData(part);
    }
    return cut.Body;
  }

  private MeshPart Upload((string Name, string Path, MeshData Mesh) part) =>
    new(
      part.Name,
      part.Path,
      part.Mesh,
      _capi.Render.UploadMultiTextureMesh(part.Mesh)
    );

  // Of two elements with one name the later in file order is the one a clip moves, as in the game.
  private static HashSet<ShapeElement> Moving(
    Shape shape,
    IReadOnlyList<string> sourced
  ) {
    var byName = new Dictionary<string, ShapeElement>();
    var byPath = new Dictionary<string, ShapeElement>();
    void Walk(ShapeElement[]? elements, string parent) {
      foreach (ShapeElement element in elements ?? []) {
        string path = parent + element.Name;
        byName[element.Name ?? ""] = element;
        byPath[path] = element;
        Walk(element.Children, path + "/");
      }
    }
    Walk(shape.Elements, "");

    var moving = new HashSet<ShapeElement>();
    foreach (
      string name in (shape.Animations ?? [])
        .SelectMany(a => a.KeyFrames)
        .SelectMany(k => k.Elements.Keys)
    )
      if (byName.TryGetValue(name, out ShapeElement? element))
        moving.Add(element);
    foreach (string path in sourced)
      if (byPath.TryGetValue(path, out ShapeElement? element))
        moving.Add(element);
    return moving;
  }

  private static void Carry(
    ShapeElement[]? elements,
    string parent,
    int part,
    HashSet<ShapeElement> moving,
    List<(string Name, string Path)> paths,
    List<Carried> carried
  ) {
    foreach (ShapeElement element in elements ?? []) {
      string path = parent + element.Name;
      int own = part;
      if (moving.Contains(element)) {
        own = paths.Count;
        paths.Add((element.Name ?? "", path));
      }
      carried.Add(new Carried(element, element.FacesResolved ?? NoFaces, own));
      Carry(element.Children, path + "/", own, moving, paths, carried);
    }
  }

  // Every element stays in the shape and only the faces of the others go, so parents still place their children and
  // the element filters match what they match on the whole shape.
  private MeshData Tesselate(
    PartMeshSpec spec,
    Shape shape,
    ITexPositionSource textures,
    List<Carried> carried,
    int part
  ) {
    foreach (Carried element in carried)
      element.Element.FacesResolved =
        element.Part == part ? element.Faces : NoFaces;
    // The tesselator counts QuantityElements down in the object it is given.
    var meta = new TesselationMetaData {
      QuantityElements = spec.Block.Shape.QuantityElements,
      SelectiveElements = spec.Drawn,
      IgnoreElements = spec.Block.Shape.IgnoreElements,
      TexSource = textures,
      TypeForLogging = spec.Block.Code.ToString(),
    };
    _capi.Tesselator.TesselateShape(meta, shape, out MeshData mesh);
    return mesh;
  }

  #endregion
}
