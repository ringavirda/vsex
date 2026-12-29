using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.StrokeCounter;

/// <summary>
/// The stroke counter fitted to a machine: fitted from the item in hand, taken off by a wrench or a break,
/// counting only while fitted, with a lid whose dials read while it is open (<see cref="CounterDeclaration"/>).
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorStrokeCounter(BlockEntity blockentity)
  : ExBlockEntityBehavior(blockentity) {
  private string[] _hiddenElements = [];
  private MotionOffset[]? _needles;

  /// <summary>True while the counter is fitted to the machine.</summary>
  public bool Fitted { get; private set; }

  /// <summary>Strokes the fitted counter has counted, its own count carried on the item stack: a counter fitted
  /// resumes the count it was taken off with.</summary>
  public int Strokes { get; private set; }

  /// <summary>True while the fitted counter's lid stands open; always false unfitted.</summary>
  public bool LidOpen { get; private set; }

  /// <summary>The machine's declared info control, needles and stroke factor.</summary>
  public CounterDeclaration Declaration { get; private set; } =
    CounterDeclaration.None;

  public override void Initialize(ICoreAPI api, JsonObject properties) {
    base.Initialize(api, properties);
    _hiddenElements =
      properties["hiddenElements"]
        .AsArray<string>([])
        ?.OfType<string>()
        .ToArray()
      ?? [];
    Declaration = CounterDeclaration.Read(
      properties,
      Blockentity.Block.Code.ToString(),
      api.Logger
    );
  }

  protected override void DeclareState(ExBlockState state) {
    state.Bool("strokeCounterFitted", () => Fitted, value => Fitted = value);
    state.Int("strokeCount", () => Strokes, value => Strokes = value);
    state.Bool(
      CounterLidClips.StateKey,
      () => LidOpen,
      value => LidOpen = value
    );
  }

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    base.OnBlockBroken(byPlayer);
    if (Api.Side == EnumAppSide.Server)
      DropWhenBroken();
  }

  /// <summary>Whether the element at <paramref name="elementPath"/> (slash-separated, as the shape names it) is hidden:
  /// the counter is unfitted and the path is a declared path or lies under one. A segment must match whole, so
  /// a declared <c>Counter</c> does not hide <c>CounterCollar</c>.</summary>
  public bool IsHidden(string elementPath) =>
    !Fitted
    && _hiddenElements.Any(declared =>
      elementPath == declared
      || elementPath.StartsWith(declared + "/", StringComparison.Ordinal)
    );

  /// <summary>The selective-element list that draws <paramref name="shape"/> as the counter leaves it: each clean
  /// subtree as "path/*", recursing under the ancestors of a hidden path and leaving the hidden paths out.</summary>
  /// <param name="shape">The machine's shape, its element names as drawn.</param>
  /// <returns>The paths in element order; empty when the shape has no elements.</returns>
  public string[] VisibleElements(Shape shape) {
    var list = new List<string>();
    foreach (ShapeElement root in shape.Elements ?? [])
      if (root.Name != null)
        CollectVisible(root, root.Name, list);
    return [.. list];
  }

  /// <summary>Narrows a construction stage's element list to what the counter shows: an entry the hidden paths
  /// do not touch stays, one that holds a hidden path is replaced by the visible subtrees under it, and one inside a
  /// hidden path is dropped.</summary>
  /// <param name="built">The stage's selective elements, each "path/*"; null for the whole shape.</param>
  /// <param name="shape">The machine's shape, its element names as drawn.</param>
  /// <returns>The elements to draw, in the order given.</returns>
  public string[] ComposeElements(string[]? built, Shape shape) {
    string[] visible = VisibleElements(shape);
    if (built == null)
      return visible;
    var composed = new List<string>();
    foreach (string entry in built) {
      if (!Touched(entry))
        composed.Add(entry);
      else
        composed.AddRange(
          visible.Where(v =>
            v.StartsWith(PathOf(entry) + "/", StringComparison.Ordinal)
          )
        );
    }
    return [.. composed];
  }

  // False when ComposeElements answers `built` whatever the shape holds.
  internal bool ReadsShape(string[]? built) =>
    built == null || built.Any(Touched);

  private static string PathOf(string entry) =>
    entry.EndsWith("/*", StringComparison.Ordinal) ? entry[..^2] : entry;

  private bool Touched(string entry) {
    string path = PathOf(entry);
    return !Fitted
      && _hiddenElements.Any(hidden =>
        hidden == path
        || hidden.StartsWith(path + "/", StringComparison.Ordinal)
        || path.StartsWith(hidden + "/", StringComparison.Ordinal)
      );
  }

  /// <summary>Flips the lid of a fitted counter for <paramref name="byPlayer"/>, whom the land claim at the machine
  /// must let use blocks there; the machine keeps no owner. Server side.</summary>
  /// <returns>True when the lid flipped; false when the counter is unfitted or the claim refuses.</returns>
  public bool TryToggleLid(IPlayer byPlayer) {
    if (
      !Fitted
      || !Api.World.Claims.TryAccess(
        byPlayer,
        Blockentity.Pos,
        EnumBlockAccessFlags.Use
      )
    )
      return false;
    LidOpen = !LidOpen;
    Blockentity.MarkDirty(true);
    return true;
  }

  /// <summary>The angle each needle stands past its zero, in degrees about the declared axis: needle k stands
  /// ticks x 18 / 10^k, wrapped to one turn, with the declared sign. Taken from the ticks alone, so the lid does not
  /// gate them; a caller shows them only while <see cref="LidOpen"/>.</summary>
  /// <returns>One angle per declared needle.</returns>
  public float[] NeedleAngles() {
    var angles = new float[Declaration.Needles.Length];
    for (int k = 0; k < angles.Length; k++)
      angles[k] = NeedleAngle(k);
    return angles;
  }

  private float NeedleAngle(int k) =>
    (float)(Strokes * 18.0 / Math.Pow(10, k) % 360.0) * Declaration.NeedleSign;

  /// <summary>One offset a declared needle, turning it about the declared axis to its angle of
  /// <see cref="NeedleAngles"/> as it stood at the last call with the lid open; no turn before the first such call.
  /// Client side, main thread.</summary>
  /// <returns>The same list at every call, filled again while <see cref="LidOpen"/>: read it before the next
  /// call.</returns>
  public IReadOnlyList<MotionOffset> NeedleOffsets() {
    _needles ??=
    [
      .. Declaration.Needles.Select(name => new MotionOffset(
        name,
        default,
        default
      )),
    ];
    if (LidOpen)
      for (int k = 0; k < _needles.Length; k++) {
        float angle = NeedleAngle(k);
        _needles[k] = _needles[k] with {
          Degrees = new Vector3(
            Declaration.NeedleAxis == 'x' ? angle : 0,
            Declaration.NeedleAxis == 'y' ? angle : 0,
            Declaration.NeedleAxis == 'z' ? angle : 0
          ),
        };
      }
    return _needles;
  }

  /// <summary>The path of each declared needle among the hidden elements, as <see cref="MotionSetup.Sourced"/>
  /// takes it; a needle no hidden path ends in is left out.</summary>
  public string[] NeedlePaths() =>
    [
      .. Declaration
        .Needles.Select(name =>
          _hiddenElements.FirstOrDefault(path =>
            path.EndsWith("/" + name, StringComparison.Ordinal)
          )
        )
        .OfType<string>(),
    ];

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (
      LidOpen
      && (
        Declaration.InfoControl == null
        || ControlHit
          .LookedAt(Blockentity.Block, Api.World, Blockentity.Pos, forPlayer)
          .Id == Declaration.InfoControl
      )
    )
      dsc.AppendLine(
        Lang.Get(
          Declaration.HalfStrokes
            ? "iiex:strokecounter-halfstrokes"
            : "iiex:strokecounter-strokes",
          Strokes * Declaration.StrokesPerTick
        )
      );
  }

  /// <summary>The verb of a click on the counter's seat with <paramref name="slot"/> in hand, or null when the click
  /// does nothing: the counter fits an unfitted seat, a wrench takes a fitted counter off, an empty hand flips a fitted
  /// counter's lid.</summary>
  /// <returns>The action to run on the server, or null.</returns>
  public Action? Verb(IPlayer byPlayer, ItemSlot? slot) {
    if (
      slot is { Empty: false }
      && !Fitted
      && StrokeCounterItemDefinitions.IsCounter(slot.Itemstack)
    )
      return () => TryFit(slot);
    if (
      Fitted
      && slot?.Itemstack?.Collectible?.Code?.FirstCodePart() == "wrench"
    )
      return () => TryRemove(byPlayer);
    if (Fitted && slot is not { Empty: false })
      return () => TryToggleLid(byPlayer);
    return null;
  }

  /// <summary>Fits the counter held in <paramref name="slot"/>, taking one, when none is fitted. Server side.</summary>
  /// <returns>True when the counter was fitted; false when the stack is not the counter item or one is already fitted.</returns>
  public bool TryFit(ItemSlot slot) {
    if (Fitted || !StrokeCounterItemDefinitions.IsCounter(slot.Itemstack))
      return false;
    int kept = ItemStrokeCounter.StrokesOf(slot.Itemstack);
    slot.TakeOut(1);
    slot.MarkDirty();
    Fitted = true;
    Strokes = kept;
    Blockentity.MarkDirty(true);
    return true;
  }

  /// <summary>Takes the fitted counter off into the player's inventory, or at the player's feet when it is full. Server side.</summary>
  /// <returns>True when the counter came off; false when none is fitted.</returns>
  public bool TryRemove(IPlayer byPlayer) {
    if (TakeCounter() is not { } counter)
      return false;
    Api.World.GiveOrDrop(
      byPlayer,
      counter,
      byPlayer.Entity?.Pos.XYZ ?? Blockentity.Pos.ToVec3d().Add(0.5, 0.5, 0.5)
    );
    return true;
  }

  /// <summary>Adds <paramref name="strokes"/> to the count while fitted; nothing counts while unfitted.</summary>
  public void CountStrokes(int strokes) {
    if (!Fitted)
      return;
    Strokes += strokes;
    Blockentity.MarkDirty();
  }

  /// <summary>Spawns the fitted counter, if any, at the machine's cell. The machine calls it when it breaks. Server side.</summary>
  public void DropWhenBroken() {
    if (TakeCounter() is { } counter)
      Api.World.SpawnItemEntity(
        counter,
        Blockentity.Pos.ToVec3d().Add(0.5, 0.5, 0.5)
      );
  }

  private void CollectVisible(
    ShapeElement element,
    string path,
    List<string> outList
  ) {
    if (!SubtreeHides(element, path)) {
      outList.Add(path + "/*");
      return;
    }
    if (element.Children != null)
      foreach (ShapeElement child in element.Children)
        if (child.Name != null)
          CollectVisible(child, path + "/" + child.Name, outList);
  }

  private bool SubtreeHides(ShapeElement element, string path) =>
    IsHidden(path)
    || (
      element.Children?.Any(child =>
        child.Name != null && SubtreeHides(child, path + "/" + child.Name)
      )
      ?? false
    );

  private ItemStack? TakeCounter() {
    Item? item = Api.World.GetItem(
      new AssetLocation("iiex:" + StrokeCounterItemDefinitions.Code)
    );
    if (!Fitted || item == null)
      return null;
    var counter = new ItemStack(item);
    ItemStrokeCounter.SetStrokes(counter, Strokes);
    Fitted = false;
    LidOpen = false;
    Strokes = 0;
    Blockentity.MarkDirty(true);
    return counter;
  }
}
