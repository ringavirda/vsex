using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Text.Progress;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Crafting.Workbench;

/// <summary>
/// The workbench's block entity: a 5x5 crafting grid over an output inventory, matched with vanilla's
/// own grid matcher, and the open or shut state of the face vice. A recipe with a craft sequence is worked
/// on the block, by holding right-click with each step's tools, and the Craft button refuses it.
/// </summary>
[BlockEntityRegister]
public class BlockEntityWorkbench
  : BlockEntityMachineStation,
    ICraftStation,
    IControlBoxSource {
  #region Shape of the bench

  /// <summary>Columns the grid offers.</summary>
  public const int GridWidth = 5;

  /// <summary>Rows the grid offers.</summary>
  public const int GridHeight = 5;

  /// <summary>Grid slots, occupying inventory indices <c>0 .. GridSlots-1</c>.</summary>
  public const int GridSlots = GridWidth * GridHeight;

  /// <summary>Output slots, occupying the indices after the grid.</summary>
  public const int OutputSlots = 1;

  /// <summary>The output slot's index, which holds what the working player could not receive and the
  /// product of a sequence of more than one step.</summary>
  public const int OutputSlot = GridSlots;

  /// <summary>The diagram slot, after the output.</summary>
  public const int DiagramSlot = GridSlots + OutputSlots;

  /// <summary>The slot of the blank seated in the face vice, after the diagram slot. The window does not show
  /// it.</summary>
  public const int ViceSlot = DiagramSlot + 1;

  /// <summary>The slot holding the bits a vice route sheds, after <see cref="ViceSlot"/>, taken with the
  /// finished part.</summary>
  public const int BitsSlot = ViceSlot + 1;

  /// <summary>The slot holding the second byproduct a vice route sheds, such as an iron part's mill scale beside
  /// its metal bit, after <see cref="BitsSlot"/>, taken with the finished part.</summary>
  public const int ScaleSlot = BitsSlot + 1;

  /// <summary>The Craft button's packet.</summary>
  public const int PacketIdCraft = FirstMachinePacketId;

  /// <summary>The window's chosen layout, sent as the UTF-8 name of the layout's first recipe, empty for
  /// none.</summary>
  public const int PacketIdLayout = FirstMachinePacketId + 1;

  /// <summary>The route picked for the blank in hand at the vice, sent as the UTF-8 name of the route's grid
  /// recipe.</summary>
  public const int PacketIdRoute = FirstMachinePacketId + 2;

  protected override MachineSlotSpec[] SlotSpecs =>
    [
      .. Enumerable.Repeat(MachineSlotSpec.AnyInput(), GridSlots),
      .. Enumerable.Repeat(MachineSlotSpec.Output(), OutputSlots),
      MachineSlotSpec.Diagram(),
      MachineSlotSpec.AnyInput(),
      MachineSlotSpec.Output(),
      MachineSlotSpec.Output(),
    ];

  public override string InventoryClassName => "workbench";

  private BenchInventory? _bench;

  /// <inheritdoc/>
  public override InventoryBase Inventory =>
    _bench ??= new BenchInventory(
      SlotSpecs,
      [.. Enumerable.Range(0, GridSlots), DiagramSlot, ViceSlot],
      () => ViceLoaded
    );

  /// <summary>The grid slots in row-major order, which is the order the matcher reads them in.</summary>
  public ItemSlot[] GridSlotArray =>
    Enumerable.Range(0, GridSlots).Select(i => Inventory[i]).ToArray();

  /// <summary>The output slots.</summary>
  public ItemSlot[] OutputSlotArray =>
    Enumerable
      .Range(GridSlots, OutputSlots)
      .Select(i => Inventory[i])
      .ToArray();

  /// <summary>Items across the grid slots.</summary>
  public int GridCount => GridSlotArray.Sum(s => s.StackSize);

  /// <summary>Items across the output slots.</summary>
  public int ProductCount => OutputSlotArray.Sum(s => s.StackSize);

  #endregion

  #region Face vice

  /// <summary>Whether the face vice is open; the shut vice holds the work.</summary>
  [Persist("viceOpen")]
  public bool ViceOpen { get; set; }

  /// <summary>The angle the vice's moving leg stands at, in degrees: <see cref="BenchDrawing.ViceOpenAngle"/> when
  /// the vice is open, the angle that brings the jaw faces to the held blank or part when it holds one, 0 for the shut
  /// vice with nothing in it. Set on the server with every change to the bench's contents; the clients play the
  /// vice's clip to it.</summary>
  [Persist("viceJaw")]
  public float ViceJaw { get; set; }

  /// <summary>Whether the finished part of a vice route waits in <see cref="OutputSlot"/>, drawn in the
  /// jaws, with its bits in <c>BitsSlot</c>; an empty-hand click on the vice takes them.</summary>
  [Persist("pieceInVice")]
  public bool PieceInVice { get; set; }

  /// <summary>Whether a blank or its finished part lies on the bench top instead of in the vice. It occupies
  /// <see cref="ViceSlot"/> and <see cref="OutputSlot"/> as the vice's work does, so the vice takes no blank
  /// meanwhile, and the grid takes no item. The bench claims the cells above the top while it lies.</summary>
  [Persist("topLaid")]
  public bool TopLaid { get; set; }

  /// <summary>Whether the top draws the output slot's stack: set when a sequence of more than one step ends,
  /// clear for anything a player could not receive.</summary>
  [Persist("outputShown")]
  public bool OutputShown { get; set; }

  /// <summary>The construction stage that pays the top; the bench is built once it is paid.</summary>
  public const string TopStage = WorkbenchLayout.Stages.Top;

  /// <summary>True once the top is paid; the window and crafts work from then, with or without the
  /// vice.</summary>
  public bool IsConstructed => StructureStanding.Of(this).Reached(TopStage);

  /// <summary>True once the vice stage is paid, which claims the vice's cells and shows its control.</summary>
  public bool ViceFitted =>
    GetBehavior<ExRightClickConstructable>()?.IsComplete ?? false;

  /// <summary>Opens or shuts the face vice and syncs it, which plays the vice's clip on the clients.
  /// Server-side.</summary>
  public void SetViceOpen(bool open) {
    ViceOpen = open;
    MarkDirty();
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    Redraw();
    if (api.Side == EnumAppSide.Client) {
      Inventory.SlotModified += _ => {
        Redraw();
        api.World.BlockAccessor.MarkBlockDirty(Pos);
      };
      RegisterGameTickListener(Cool, CoolIntervalMs);
    } else {
      if (api is ICoreServerAPI sapi)
        sapi.Event.AfterActiveSlotChanged += OnWorkerSlotChanged;
      Inventory.SlotModified += _ => {
        if (Layout.Length > 0 && GroupNamed(Layout) == null)
          Layout = "";
        if (
          PieceInVice
          && Inventory[OutputSlot].Empty
          && Inventory[BitsSlot].Empty
          && Inventory[ScaleSlot].Empty
        ) {
          PieceInVice = false;
          FreeVice();
        }
        MarkDirty();
      };
    }
  }

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    KeepWork();
    base.OnBlockBroken(byPlayer);
  }

  public override void OnBlockRemoved() {
    Detach();
    FreeCellReach.Forget(Pos);
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    Detach();
    FreeCellReach.Forget(Pos);
    base.OnBlockUnloaded();
  }

  #endregion

  #region Interaction

  /// <summary>Right-click: toggles the bench window.</summary>
  public void OnInteract(IPlayer byPlayer) => ToggleWindow(byPlayer);

  protected override GuiDialogBlockEntity CreateDialog(ICoreClientAPI capi) =>
    new GuiDialogWorkbench(
      Lang.Get("iiex:workbench-title"),
      Inventory,
      Pos,
      capi
    );

  protected override bool OnStationPacket(
    IPlayer player,
    int packetid,
    byte[] data
  ) {
    if (!IsConstructed)
      return false;
    if (packetid == PacketIdLayout) {
      SetLayout(System.Text.Encoding.UTF8.GetString(data ?? []));
      return true;
    }
    if (packetid == PacketIdRoute) {
      if (data is { Length: > 0 })
        SeatPicked(player, System.Text.Encoding.UTF8.GetString(data));
      return true;
    }
    if (packetid != PacketIdCraft)
      return false;

    TryCraft(player);
    return true;
  }

  #endregion

  #region The work on the top

  // Meshed on the main thread; OnTesselation runs on a chunk worker and reads only the list it finds.
  private IReadOnlyList<(MeshData Mesh, float[] Matrix)> _drawn = [];

  /// <summary>Redraws the work after any change to the bench's contents; the client rebuilds what the top
  /// shows before the chunk is tesselated again.</summary>
  public override void MarkDirty(
    bool redrawOnClient = false,
    IPlayer? skipPlayer = null
  ) {
    if (Api?.Side == EnumAppSide.Server)
      ViceJaw = JawAngle();
    Redraw();
    base.MarkDirty(redrawOnClient, skipPlayer);
  }

  private float JawAngle() {
    if (ViceOpen)
      return BenchDrawing.ViceOpenAngle;
    if (TopLaid || ViceDraw(0f) is not { } draw || Api == null)
      return 0f;
    if (BenchPiece.Mesh(Api, draw.Drawn) is { } mesh)
      return BenchDrawing.JawAngle(mesh, draw.Matrix);
    return BenchPiece.Bounds(Api, draw.Drawn) is { } bounds
      ? BenchDrawing.JawAngle(
        16f * BenchDrawing.PosedBox(bounds.Min, bounds.Max, draw.Matrix).ZSize
      )
      : 0f;
  }

  /// <summary>The transform that holds a piece in the vice: the route's pose, the same for the blank, every stage of
  /// the work and the finished part, which adds the route's turn for a part whose shape stands in another frame.</summary>
  /// <param name="route">The vice route the piece is worked on; null for none.</param>
  /// <param name="finished">Whether the piece is the route's finished part.</param>
  /// <param name="min">Lowest corner of the piece's bounds, for a route that declares no pose.</param>
  /// <param name="max">Highest corner of the piece's bounds, for a route that declares no pose.</param>
  /// <param name="angle">The block's shape rotation about Y, in degrees.</param>
  /// <returns>A 4 x 4 matrix for <c>ITerrainMeshPool.AddMeshData</c>; <see cref="BenchDrawing.Clamp"/> of the bounds
  /// when the route declares no pose.</returns>
  internal static float[] ViceMatrix(
    ResolvedJob? route,
    bool finished,
    Vec3f min,
    Vec3f max,
    float angle
  ) =>
    ViceRoutes.Hold(route, finished, angle)
    ?? BenchDrawing.Clamp(min, max, angle);

  /// <summary>What the vice draws, from the bench's synced state: the stack whose shape is drawn, the stage shape it
  /// is drawn from and the transform it is drawn under.</summary>
  /// <param name="angle">The block's shape rotation about Y, in degrees.</param>
  /// <returns>Null when the vice is not fitted, holds nothing, its piece is held on the top, or the stack has no
  /// shape.</returns>
  internal (ItemStack Drawn, string? Stage, float[] Matrix)? ViceDraw(
    float angle
  ) {
    ItemStack? held = WorkStack();
    if (!ViceFitted || held == null || Api == null)
      return null;
    ResolvedJob? route = ViceRoute();
    if (ViceRoutes.PlaceOf(route) == BenchDrawing.AtTop)
      return null;
    ItemStack frame = PieceInVice ? ViceRoutes.BlankOf(route) ?? held : held;
    if (BenchPiece.Bounds(Api, frame) is not { } bounds)
      return null;
    return (
      held,
      StageShape(),
      ViceMatrix(route, PieceInVice, bounds.Min, bounds.Max, angle)
    );
  }

  // The route the vice's piece is worked on: the seated blank's, or the one that made the finished part.
  private ResolvedJob? ViceRoute() =>
    Api == null ? null
    : PieceInVice
      ? ViceRoutes.Making(Api.World, Inventory[OutputSlot].Itemstack, _runName)
    : SeatedRoute();

  /// <summary>The layout the top draws the bill of: the name of the first recipe of the layout the window
  /// chose, empty for none. Synced to every client; cleared when the diagram no longer keys the layout.</summary>
  [Persist("layout")]
  public string Layout { get; set; } = "";

  /// <summary>Chooses the layout the top draws. Server-side.</summary>
  /// <param name="name">The first recipe's name of a layout of the diagram in the diagram slot; anything
  /// else, empty included, clears the choice.</param>
  public void SetLayout(string name) {
    if (GroupNamed(name) == null)
      name = "";
    if (Layout == name)
      return;
    Layout = name;
    MarkDirty();
  }

  private IReadOnlyList<GridRecipe>? GroupNamed(string name) {
    if (name.Length == 0 || Api == null)
      return null;
    return WorkbenchPatterns
      .Groups(Api.World, DiagramCode)
      .FirstOrDefault(g => g[0].Name?.ToString() == name);
  }

  private List<ItemStack?> Shown() {
    ItemSlot[] grid = GridSlotArray;
    var shown = new List<ItemStack?>(new ItemStack?[grid.Length]);
    if ((GroupNamed(Layout) ?? Joined()) is not { } layout)
      return shown;
    bool[] taken = WorkbenchPatterns.Taken(layout, grid);
    for (int i = 0; i < grid.Length; i++)
      if (taken[i])
        shown[i] = grid[i].Itemstack;
    return shown;
  }

  private IReadOnlyList<GridRecipe>? Joined() {
    if (
      Api is not ICoreClientAPI { World.Player: { } player }
      || LaidRecipe(player) is not { } recipe
      || RecipeDiagram.Of(recipe) != null
      || (
        CraftSequenceRegistry.Shared.Sequence(Machine, recipe.Name?.ToString())
          is not { Steps.Length: > 1 }
        && recipe.Output?.ResolvedItemStack?.Collectible.Code.Path.StartsWith(
          "rollset-"
        ) != true
      )
    )
      return null;
    return [recipe];
  }

  private void Redraw() {
    if (Api is not ICoreClientAPI capi)
      return;

    var mesher = new BenchItemMesher(capi);
    float angle = Block?.Shape?.rotateY ?? 0f;
    var drawn = new List<(MeshData, float[])>();
    DrawHeld(mesher, angle, drawn);
    var standing =
      new List<(
        MeshData Mesh,
        Vec3f Min,
        Vec3f Max,
        BenchDrawing.Cell Place
      )>();
    var heaps = new List<List<(MeshData Mesh, float[] Pose)>>();
    if (ChipPile() is { } chips)
      DrawPile(mesher, chips, heaps, standing, Pos, 0);
    var grid = Shown();
    List<BenchDrawing.Laying> piles = BenchDrawing.Piles(grid);
    foreach (
      BenchDrawing.Laying laying in BenchDrawing.Laid(
        grid,
        OutputShown ? Inventory[OutputSlot].Itemstack : null
      )
    ) {
      if (laying.Step == 0)
        DrawProduct(mesher, laying, angle, drawn);
      else
        DrawPile(
          mesher,
          laying,
          heaps,
          standing,
          Pos,
          piles.FindIndex(p => ReferenceEquals(p.Stack, laying.Stack)) + 1
        );
    }
    List<(Vec3f Min, Vec3f Max, BenchDrawing.Cell Place)> pieces =
    [
      .. standing.Select(p => (p.Min, p.Max, p.Place)),
    ];
    Settle(heaps, pieces, angle, drawn);
    List<float[]> lying = BenchDrawing.LayBeside(pieces, angle);
    drawn.AddRange(standing.Select((p, i) => (p.Mesh, lying[i])));
    _drawn = drawn;
    _drawnKey = DrawKey();
  }

  private string? _drawnKey;

  private const int CoolIntervalMs = 1000;

  // A cooling stack sends no sync.
  private void Cool(float dt) {
    if (DrawKey() == _drawnKey)
      return;
    Redraw();
    Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  // Everything the work on the top is drawn from that a sync carries, and each stack's heat band; a step's progress is
  // no part of it. A stack read from a save has no Collectible until the block entity initializes, so it is keyed by its id.
  private string DrawKey() =>
    string.Join(
      '|',
      ViceFitted,
      TopLaid,
      PieceInVice,
      OutputShown,
      Layout,
      _runName,
      _step,
      string.Join(
        ',',
        Enumerable
          .Range(0, Inventory.Count)
          .Select(i => Inventory[i])
          .Select(s =>
            s.Empty
              ? ""
              : $"{s.Itemstack.Class}{s.Itemstack.Id}x{s.StackSize}@{(Api == null ? 0 : BenchItemMesher.BandOf(Api.World, s.Itemstack))}"
          )
      )
    );

  private readonly Dictionary<string, ItemStack?> _named = [];

  private ItemStack? Named(string code) {
    if (_named.TryGetValue(code, out ItemStack? stack))
      return stack;
    var at = new AssetLocation(code);
    CollectibleObject? found =
      (CollectibleObject?)Api?.World.GetItem(at) ?? Api?.World.GetBlock(at);
    stack = found == null ? null : new ItemStack(found);
    _named[code] = stack;
    return stack;
  }

  /// <summary>The stack the vice shows: the finished part when it holds one, else the item the seated route's
  /// steps so far draw, else the seated blank. The drawn item is never in a slot.</summary>
  internal ItemStack? WorkStack() {
    if (PieceInVice)
      return Inventory[OutputSlot].Itemstack;
    ItemStack? blank = Inventory[ViceSlot].Itemstack;
    if (
      blank != null
      && RouteDone() is ( { } sequence, int reached)
      && sequence.DrawnBefore(reached) is { } code
      && Named(code) is { } drawn
    )
      return drawn;
    return blank;
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    ViceInfo(
      dsc,
      (key, args) => Lang.Get(key, args),
      k => Lang.HasTranslation(k)
    );
  }

  /// <summary>Adds the lines of the seated blank's work to the block info: its route, the step it is on and how
  /// far that step has gone, in the step's own terms.</summary>
  /// <param name="dsc">The block info being built; unchanged when no blank is seated.</param>
  /// <param name="say">Translates a full lang key with its arguments.</param>
  /// <param name="has">Whether a full lang key has a translation.</param>
  internal void ViceInfo(
    StringBuilder dsc,
    System.Func<string, object[], string> say,
    System.Func<string, bool> has
  ) {
    if (
      Api == null
      || PieceInVice
      || SeatedRoute() is not { } route
      || ViceRoutes.Sequence(route) is not { } sequence
    )
      return;
    int step = Math.Min(
      ViceRoutes.Names(route, _runName) ? _step : 0,
      sequence.Steps.Length - 1
    );
    CraftStep current = sequence.Steps[step];
    dsc.AppendLine(
      say(
        IiexLang.WorkbenchInfoRoute,
        [route.Output.ResolvedItemStack.GetName()]
      )
    );
    dsc.AppendLine(
      say(
        IiexLang.WorkbenchInfoStep,
        [
          step + 1,
          sequence.Steps.Length,
          current.Help == null ? "" : say(current.Help, []),
        ]
      )
    );
    dsc.AppendLine(
      ViceProgressText.Line(
        current,
        step == _step ? _within : 0f,
        say,
        has,
        sequence.Teeth
      )
    );
  }

  /// <summary>The shape the seated blank is drawn from, by the cuts its route has made so far.</summary>
  /// <returns>The <see cref="CraftStep.Shape"/> of the latest step the run has completed that names one; null when
  /// the vice holds a finished part or no blank, or no completed step names a shape.</returns>
  internal string? StageShape() =>
    PieceInVice || RouteDone() is not ( { } sequence, int reached)
      ? null
      : sequence.ShapeBefore(reached);

  private (CraftSequence? Sequence, int Reached) RouteDone() {
    if (PieceInVice)
      return
        Api != null
        && ViceRoutes.Making(
          Api.World,
          Inventory[OutputSlot].Itemstack,
          _runName
        )
          is { } made
        && ViceRoutes.Sequence(made) is { } done
        ? (done, done.Steps.Length)
        : (null, 0);
    if (SeatedRoute() is not { } route)
      return (null, 0);
    return (
      ViceRoutes.Sequence(route),
      ViceRoutes.Names(route, _runName) ? _step : 0
    );
  }

  /// <summary>The heap of chips the worked route has shed so far, at <see cref="BenchDrawing.ChipCell"/> for
  /// a route held in the vice and <see cref="BenchDrawing.TopChipCell"/> for one laid on the top.</summary>
  /// <returns>The heap, or null when neither the vice is fitted nor a piece lies on the top, nothing is
  /// worked, or no cut has been made.</returns>
  internal BenchDrawing.Laying? ChipPile() {
    if (
      (!ViceFitted && !TopLaid)
      || Api == null
      || RouteDone() is not ( { } sequence, int reached)
      || sequence.ChipsCode is not { } code
      || Named(code) is not { } chips
    )
      return null;
    int cuts = sequence.CutsBefore(reached);
    ResolvedJob? route = PieceInVice
      ? ViceRoutes.Making(Api.World, Inventory[OutputSlot].Itemstack, _runName)
      : SeatedRoute();
    return cuts == 0
      ? null
      : new BenchDrawing.Laying(
        chips,
        ViceRoutes.PlaceOf(route) == BenchDrawing.AtTop
          ? BenchDrawing.TopChipCell
          : BenchDrawing.ChipCell,
        Math.Clamp(cuts, 1, 4)
      );
  }

  private void DrawHeld(
    BenchItemMesher mesher,
    float angle,
    List<(MeshData, float[])> drawn
  ) {
    ItemStack? held = WorkStack();
    if ((!ViceFitted && !TopLaid) || held == null || Api == null)
      return;
    ResolvedJob? route = ViceRoute();
    // The item a route draws is never in a slot: it takes the heat of the stack it stands for.
    ItemStack? heated = Inventory[
      PieceInVice ? OutputSlot : ViceSlot
    ].Itemstack;
    if (ViceRoutes.PlaceOf(route) == BenchDrawing.AtTop)
      DrawPiece(
        mesher,
        held,
        PieceInVice ? ViceRoutes.BlankOf(route) : null,
        StageShape(),
        angle,
        ViceRoutes.TurnedOver(route),
        heated,
        drawn
      );
    else if (
      ViceDraw(angle) is { } draw
      && mesher.Mesh(draw.Drawn, draw.Stage, heated) is { } mesh
    )
      drawn.Add((mesh, draw.Matrix));
  }

  private static void DrawPiece(
    BenchItemMesher mesher,
    ItemStack stack,
    ItemStack? blank,
    string? stage,
    float angle,
    bool turnedOver,
    ItemStack? heatOf,
    List<(MeshData, float[])> drawn
  ) {
    if (
      mesher.Mesh(stack, stage, heatOf) is not { } mesh
      || FrameOf(mesher, stack, blank, stage, mesh) is not { } frame
    )
      return;
    (Vec3f min, Vec3f max) = BenchItemMesher.Bounds(frame);
    drawn.Add((mesh, BenchDrawing.Lay(min, max, angle, turnedOver)));
  }

  // The mesh a piece is placed by: the blank's own, so the piece keeps its place as the stage meshes shed metal
  // and at the finish.
  private static MeshData? FrameOf(
    BenchItemMesher mesher,
    ItemStack stack,
    ItemStack? blank,
    string? stage,
    MeshData mesh
  ) =>
    blank != null ? mesher.Mesh(blank)
    : stage == null ? mesh
    : mesher.Mesh(stack);

  private static void DrawProduct(
    BenchItemMesher mesher,
    BenchDrawing.Laying laying,
    float angle,
    List<(MeshData, float[])> drawn
  ) {
    if (mesher.Mesh(laying.Stack) is not { } mesh)
      return;
    (Vec3f min, Vec3f max) = BenchItemMesher.Bounds(mesh);
    drawn.Add((mesh, BenchDrawing.LayProduct(min, max, angle)));
  }

  // Adds one heap, posed facing north, or the copies of a piece that lies on the top at true size.
  private static void DrawPile(
    BenchItemMesher mesher,
    BenchDrawing.Laying laying,
    List<List<(MeshData, float[])>> heaps,
    List<(MeshData, Vec3f, Vec3f, BenchDrawing.Cell)> standing,
    BlockPos pos,
    int ordinal
  ) {
    BenchDrawing.Cell place = laying.Cell;
    if (mesher.Pile(laying.Stack, laying.Step) is { } pile) {
      heaps.Add([
        (
          pile,
          BenchDrawing.Stand(
            new Vec3f(0f, 0f, 0f),
            new Vec3f(1f, 1f, 1f),
            place.X,
            place.Z,
            0f,
            BenchDrawing.PileScale,
            0f
          )
        ),
      ]);
      return;
    }

    if (mesher.Mesh(laying.Stack) is not { } mesh)
      return;
    (Vec3f min, Vec3f max) = BenchItemMesher.Bounds(mesh);
    if (BenchDrawing.Stands(min, max) || BenchDrawing.OnEdge(min, max)) {
      standing.AddRange(
        Enumerable.Repeat((mesh, min, max, place), laying.Step)
      );
      return;
    }
    float scale = BenchItemMesher.GroundScaleOf(laying.Stack);
    var copies = new List<(MeshData, float[])>();
    for (int copy = 0; copy < laying.Step; copy++) {
      (float dx, float dz, int layer) = BenchDrawing.HeapOffset(copy);
      HandLaid.Pose hand = HandLaid.Of((ordinal * 4) + copy, pos);
      copies.Add(
        (
          mesh,
          BenchDrawing.Stand(
            min,
            max,
            place.X + (dx * place.Size) + (hand.X / 16f),
            place.Z + (dz * place.Size) + (hand.Z / 16f),
            layer * (max.Y - min.Y) * scale,
            scale,
            0f,
            hand.YawDegrees
          )
        )
      );
    }
    heaps.Add(copies);
  }

  // A heap moves as one.
  private static void Settle(
    List<List<(MeshData Mesh, float[] Pose)>> heaps,
    List<(Vec3f Min, Vec3f Max, BenchDrawing.Cell Place)> pieces,
    float angle,
    List<(MeshData, float[])> drawn
  ) {
    List<float[]> north = BenchDrawing.LayBeside(pieces, 0f);
    List<Vec3f> moves = BenchDrawing.Settle(
      [.. heaps.Select(BoxOf)],
      [
        .. pieces.Select(
          (p, i) => BenchDrawing.PosedBox(p.Min, p.Max, north[i])
        ),
      ]
    );
    for (int i = 0; i < heaps.Count; i++)
      drawn.AddRange(
        heaps[i]
          .Select(c => (c.Mesh, BenchDrawing.Moved(c.Pose, moves[i], angle)))
      );
  }

  private static Cuboidf BoxOf(List<(MeshData Mesh, float[] Pose)> heap) {
    List<Cuboidf> boxes =
    [
      .. heap.Select(c =>
      {
        (Vec3f min, Vec3f max) = BenchItemMesher.Bounds(c.Mesh);
        return BenchDrawing.PosedBox(min, max, c.Pose);
      }),
    ];
    return new Cuboidf(
      boxes.Min(b => b.X1),
      boxes.Min(b => b.Y1),
      boxes.Min(b => b.Z1),
      boxes.Max(b => b.X2),
      boxes.Max(b => b.Y2),
      boxes.Max(b => b.Z2)
    );
  }

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    foreach ((MeshData mesh, float[] matrix) in _drawn)
      mesher.AddMeshData(mesh, matrix);
    return base.OnTesselation(mesher, tesselator);
  }

  #endregion

  #region Sequences

  private const string StepKey = "sequenceStep";

  private const string RecipeKey = "sequenceRecipe";

  private const string WithinKey = "stepWithin";

  private int _step;

  private float _within;

  private string _runName = "";

  /// <summary>The step of the laid sequence the player is on, from 0; synced to clients for the help line.</summary>
  public int SequenceStep => _step;

  /// <summary>How far the current step of the seated blank's route has gone: hits for a counted step, held
  /// seconds for a timed one; 0 at the start of a step. Synced to clients for the block info.</summary>
  public float StepWithin => _within;

  private void SyncRun(string name, int step, float within = 0f) {
    if (_step == step && _runName == name && _within == within)
      return;
    _step = step;
    _runName = name;
    _within = within;
    MarkDirty();
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetInt(StepKey, _step);
    tree.SetString(RecipeKey, _runName);
    tree.SetFloat(WithinKey, _within);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _step = tree.GetInt(StepKey);
    _runName = tree.GetString(RecipeKey, "");
    _within = tree.GetFloat(WithinKey);
    bool looksSame = DrawKey() == _drawnKey;
    if (!looksSame)
      Redraw();
    ReindexPiece();
    if (Api is ICoreClientAPI && !looksSame)
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  /// <summary>The machine key the bench's craft sequences are filed under.</summary>
  public const string Machine = "workbench";

  /// <summary>The code the bench's lines to the working player are sent under: its step and made lines as
  /// notices, its refusals as error lines above the hotbar.</summary>
  public const string StepLineCode = "iiex-workbench-work";

  /// <summary>The id of the control whose boxes the laid piece adds to the jaw cell.</summary>
  public const string PieceControl = "piece";

  private CraftSequenceRun? _run;
  private GridRecipe? _runRecipe;

  // The vice route the run works, when the run is a vice route's; null for a laid recipe's run.
  private ResolvedJob? _runJob;
  private int _runShift;
  private int _runOffset;
  private float _runBase;
  private IReadOnlyList<CraftOrder>? _orders;
  private float _lastUsed;
  private bool _working;
  private bool _idle;
  private ICraftEffects? _effects;
  private int _clientSwings;
  private int _clientStep;
  private string? _clientPlaying;
  private EntityAgent? _clientHolder;
  private long _clientWatch;
  private string? _watchCode;
  private EntityAgent? _watchHolder;
  private float _watchLingerMs;
  private string? _workerUid;
  private long _lastFrameMs;

  /// <summary>Milliseconds without a frame of the hold after which another player's click takes the bench over.</summary>
  internal const long HoldGapMs = 1000;

  /// <summary>Milliseconds the client watch keeps stopping the swing after the hold ends, so a start packet
  /// that lands after the client's own stop is stopped too.</summary>
  private const float WatchLingerMs = 1000f;

  private const int WatchIntervalMs = 50;

  /// <summary>Where the holder's animations start and stop; tests replace it.</summary>
  internal System.Func<Entity, ICraftEffects> Effects =
    e => new EntityCraftEffects(e);
  private bool _told;

  /// <summary>The full code of the diagram in <see cref="DiagramSlot"/>.</summary>
  /// <returns>The code, or null when the slot is empty.</returns>
  public string? DiagramCode =>
    Inventory[DiagramSlot].Itemstack?.Collectible?.Code.ToString();

  /// <summary>The loaded grid recipe the grid satisfies at this bench under the diagram in
  /// <see cref="DiagramSlot"/>, a sequenced one included. Recipes keyed to a diagram are tried before the
  /// others, and one of the others is not taken while every laid cell fits a recipe of the diagram.</summary>
  /// <param name="forPlayer">The player whose traits the recipe match reads.</param>
  /// <returns>The first matching recipe, or null when none matches, the match is held back for the diagram or
  /// the bench has no api.</returns>
  public GridRecipe? LaidRecipe(IPlayer forPlayer) {
    if (Api == null || GridSlotArray.All(s => s.Empty))
      return null;
    IList<GridRecipe> recipes = Api.World.GridRecipes;
    if (_laidKey?.Matches(this, forPlayer, recipes) == true)
      return _laidResult;
    GridRecipe? found;
    using (CraftSequenceGate.At(Machine, DiagramCode))
      found = recipes
        .Where(r => RecipeDiagram.Of(r) != null)
        .Concat(recipes.Where(r => RecipeDiagram.Of(r) == null))
        .FirstOrDefault(r =>
          r.Matches(forPlayer, Api.World, GridSlotArray, GridWidth)
        );
    if (found != null && RecipeDiagram.Of(found) == null && PartwayToDiagram())
      found = null;
    _laidKey = new LaidKey(this, forPlayer, recipes);
    _laidResult = found;
    return found;
  }

  // Whether the grid holds nothing that some recipe of the laid diagram does not want in its cell.
  private bool PartwayToDiagram() =>
    WorkbenchPatterns
      .Members(Api!.World, DiagramCode)
      .Any(r =>
        WorkbenchPatterns
          .Cells(r, GridSlotArray, Api.World)
          .All(c => c.Mark != WorkbenchMark.Wrong)
      );

  /// <summary>What <see cref="LaidRecipe"/> read to find its recipe: the grid and diagram stacks (cloned),
  /// the player's uid, class and traits, and the loaded recipe list.</summary>
  private sealed class LaidKey {
    private readonly ItemStack?[] _stacks;
    private readonly string? _uid;
    private readonly string? _class;
    private readonly string[]? _traits;
    private readonly IList<GridRecipe> _recipes;
    private readonly int _count;

    public LaidKey(
      BlockEntityWorkbench bench,
      IPlayer player,
      IList<GridRecipe> recipes
    ) {
      _stacks =
      [
        .. bench
          .GridSlotArray.Append(bench.Inventory[DiagramSlot])
          .Select(s => s.Itemstack?.Clone()),
      ];
      _uid = player.PlayerUID;
      (_class, _traits) = Traits(player);
      _recipes = recipes;
      _count = recipes.Count;
    }

    public bool Matches(
      BlockEntityWorkbench bench,
      IPlayer player,
      IList<GridRecipe> recipes
    ) {
      if (!ReferenceEquals(_recipes, recipes) || _count != recipes.Count)
        return false;
      if (_uid != player.PlayerUID)
        return false;
      (string? cls, string[]? traits) = Traits(player);
      if (_class != cls || !(_traits ?? []).SequenceEqual(traits ?? []))
        return false;
      IWorldAccessor world = bench.Api!.World;
      int i = 0;
      foreach (
        ItemSlot slot in bench.GridSlotArray.Append(
          bench.Inventory[DiagramSlot]
        )
      ) {
        ItemStack? a = _stacks[i++];
        ItemStack? b = slot.Itemstack;
        if (a == null || b == null) {
          if (a != b)
            return false;
        } else if (a.StackSize != b.StackSize || !a.Equals(world, b))
          return false;
      }
      return true;
    }

    private static (string?, string[]?) Traits(IPlayer player) {
      SyncedTreeAttribute? watched = player.Entity?.WatchedAttributes;
      return (
        watched?.GetString("characterClass"),
        watched?.GetStringArray("extraTraits")
      );
    }
  }

  private LaidKey? _laidKey;
  private GridRecipe? _laidResult;

  /// <summary>The lang key of the line saying which ingredient of the diagram's bill the grid mixes variants
  /// of.</summary>
  /// <returns>The key, or null when the grid mixes nothing the bench has a line for or the bench has no
  /// api.</returns>
  public string? MixedBillKey() {
    if (Api == null)
      return null;
    string? capture = WorkbenchPatterns.MixedCapture(
      Api.World,
      DiagramCode,
      GridSlotArray
    );
    string key = "iiex:workbench-onekind-" + capture;
    return capture != null && Lang.HasTranslation(key) ? key : null;
  }

  /// <summary>The craft sequence the grid is laid for.</summary>
  /// <param name="forPlayer">The player whose traits the recipe match reads.</param>
  /// <returns>The sequence of the recipe the grid satisfies, or null when the grid satisfies none or a
  /// recipe without a sequence.</returns>
  public CraftSequence? LaidSequence(IPlayer forPlayer) =>
    SeatedRoute() is { } route
      ? ViceRoutes.Sequence(route)
      : CraftSequenceRegistry.Shared.Sequence(
        Machine,
        LaidRecipe(forPlayer)?.Name?.ToString()
      );

  /// <summary>The vice route of the blank seated in the vice.</summary>
  /// <returns>The route, or null when the vice holds no blank some route takes.</returns>
  public ResolvedJob? SeatedRoute() =>
    Api == null
      ? null
      : ViceRoutes.For(Api.World, Inventory[ViceSlot].Itemstack);

  /// <summary>Whether a stack is a blank some vice route takes.</summary>
  /// <param name="stack">The stack in hand; null for none.</param>
  public bool TakesBlank(ItemStack? stack) =>
    Api != null && ViceRoutes.For(Api.World, stack) != null;

  /// <summary>Whether the vice holds a blank or a finished part.</summary>
  public bool ViceLoaded => PieceInVice || !Inventory[ViceSlot].Empty;

  /// <summary>Seats the stack in hand as the vice's blank and shuts the vice on it. Server-side.</summary>
  /// <param name="byPlayer">The player whose active hand holds a blank some vice route takes.</param>
  /// <returns>True when the blank was seated; false when the vice is loaded or still holds the last work, the
  /// bench has no vice, the hand holds no blank, or several routes take the blank (<see cref="SeatPicked"/> seats it). A blank taken out half worked goes on from the step it had
  /// reached.</returns>
  public bool Seat(IPlayer byPlayer) => Seat(byPlayer, null);

  /// <summary>Seats the stack in hand for the route a player picked and writes the pick on the blank.</summary>
  /// <param name="byPlayer">The picking player; their active hand holds the blank.</param>
  /// <param name="recipe">The picked route's job id, or an older key it answers to.</param>
  /// <returns>False, changing nothing, when no route offered for the blank has that name, or
  /// <see cref="Seat(IPlayer)"/>, or <see cref="Lay(IPlayer)"/> for a blank that lies on the top, refuses.</returns>
  public bool SeatPicked(IPlayer byPlayer, string recipe) =>
    Api != null
    && ViceRoutes
      .Offered(Api.World, byPlayer.Entity.RightHandItemSlot.Itemstack)
      .Any(r => ViceRoutes.Names(r, recipe))
    && (
      LaysOnTop(byPlayer.Entity.RightHandItemSlot.Itemstack)
        ? Lay(byPlayer, recipe)
        : Seat(byPlayer, recipe)
    );

  /// <summary>Whether several routes take a stack, so a player picks one before it is seated or laid. A blank taken
  /// out half worked keeps its route and needs no pick.</summary>
  /// <param name="stack">The stack in hand; null for none.</param>
  public bool NeedsPick(ItemStack? stack) =>
    Api != null && ViceRoutes.Offered(Api.World, stack).Count > 1;

  /// <summary>Opens vanilla's recipe picker on the client for the routes of the blank in hand; a pick sends
  /// <see cref="PacketIdRoute"/>, closing it with none sends nothing and the blank stays in the hand.</summary>
  /// <param name="blank">The stack in hand.</param>
  /// <param name="routes">The routes it takes, more than one.</param>
  public void OpenPicker(ItemStack blank, IReadOnlyList<ResolvedJob> routes) {
    if (Api is not ICoreClientAPI capi)
      return;
    _picker?.Dispose();
    _picker = new GuiDialogBlockEntityRecipeSelector(
      Lang.Get("iiex:workbench-pick-route"),
      [.. routes.Select(r => r.Output.ResolvedItemStack)],
      index =>
        capi.Network.SendBlockEntityPacket(
          Pos,
          PacketIdRoute,
          System.Text.Encoding.UTF8.GetBytes(routes[index].Job.Id)
        ),
      () => { },
      Pos,
      capi
    );
    _picker.TryOpen();
  }

  private GuiDialogBlockEntityRecipeSelector? _picker;

  private bool Seat(IPlayer byPlayer, string? recipe) {
    ItemSlot hand = byPlayer.Entity.RightHandItemSlot;
    if (
      Api?.Side != EnumAppSide.Server
      || !ViceFitted
      || ViceLoaded
      || !TakesBlank(hand.Itemstack)
      || LaysOnTop(hand.Itemstack)
      || (recipe == null && NeedsPick(hand.Itemstack))
    )
      return false;
    if (!Inventory[OutputSlot].Empty) {
      TellOutputFull(byPlayer);
      return false;
    }
    if (ByproductsLeft)
      return Refuse(byPlayer, "iiex:workbench-byproducts");

    (int reached, float within) = Load(hand, recipe);
    SyncRun(ViceRoutes.Key(SeatedRoute()) ?? "", reached, within);
    SetViceOpen(false);
    return true;
  }

  // Moves one blank from the hand to the vice's slot with its route on it: the picked one, else the one it was
  // half worked on.
  private (int Reached, float Within) Load(ItemSlot hand, string? recipe) {
    ItemStack blank = hand.TakeOut(1);
    hand.MarkDirty();
    int reached = WorkProgress.Step(blank.Attributes);
    float within = WorkProgress.Within(blank.Attributes);
    string? route = recipe ?? WorkProgress.Route(blank.Attributes);
    WorkProgress.Clear(blank.Attributes);
    if (route != null)
      blank.Attributes.SetString(WorkProgress.RouteKey, route);
    Inventory[ViceSlot].Itemstack = blank;
    _run = null;
    _runRecipe = null;
    _runJob = null;
    return (reached, within);
  }

  /// <summary>Whether a stack is a blank whose route lays it on the bench top rather than holding it in the
  /// vice.</summary>
  /// <param name="stack">The stack in hand; null for none.</param>
  public bool LaysOnTop(ItemStack? stack) =>
    Api != null
    && ViceRoutes.PlaceOf(ViceRoutes.For(Api.World, stack))
      == BenchDrawing.AtTop;

  /// <summary>Lays the stack in hand on the bench top as the blank to work. Server-side. Refuses, with a line to
  /// the player, when a grid slot holds an item, a diagram is in its slot, the vice or the top holds work or
  /// the last part, or a cell the piece enters that the bench does not claim is not free.</summary>
  /// <param name="byPlayer">The player whose active hand holds a blank whose route lays it on the top.</param>
  /// <returns>True when the blank was laid; false also when several routes take it (<see cref="SeatPicked"/> lays
  /// it). A blank taken out half worked goes on from the step it had reached.</returns>
  public bool Lay(IPlayer byPlayer) => Lay(byPlayer, null);

  private bool Lay(IPlayer byPlayer, string? recipe) {
    ItemSlot hand = byPlayer.Entity.RightHandItemSlot;
    if (
      Api?.Side != EnumAppSide.Server
      || !IsConstructed
      || !LaysOnTop(hand.Itemstack)
      || (recipe == null && NeedsPick(hand.Itemstack))
    )
      return false;
    if (GridCount > 0)
      return Refuse(byPlayer, "iiex:workbench-top-grid");
    if (DiagramCode != null)
      return Refuse(byPlayer, "iiex:workbench-top-diagram");
    if (ViceLoaded)
      return Refuse(byPlayer, "iiex:workbench-top-loaded");
    if (!Inventory[OutputSlot].Empty) {
      TellOutputFull(byPlayer);
      return false;
    }
    if (ByproductsLeft)
      return Refuse(byPlayer, "iiex:workbench-byproducts");
    if (
      Block is BlockWorkbench bench
      && PieceBox(hand.Itemstack!) is { } box
      && !bench.RoomForPiece(Api.World, Pos, box, byPlayer)
    )
      return Refuse(byPlayer, "iiex:workbench-top-room");
    if (
      Block is BlockWorkbench laid
      && PieceBox(hand.Itemstack!) is { } at
      && laid.EntityWherePieceLies(Api.World, Pos, at)
    )
      return Refuse(byPlayer, "game:placefailure-entityintersecting");

    (int reached, float within) = Load(hand, recipe);
    TopLaid = true;
    ClaimCells();
    SyncRun(ViceRoutes.Key(SeatedRoute()) ?? "", reached, within);
    MarkDirty();
    return true;
  }

  private bool Refuse(IPlayer player, string key) {
    if (player is IServerPlayer server)
      server.SendIngameError(StepLineCode, Lang.GetL(server.LanguageCode, key));
    return false;
  }

  /// <summary>Tells a player holding a top blank that it goes on the top, not in the vice.</summary>
  /// <param name="byPlayer">The player who clicked the vice.</param>
  public void TellTop(IPlayer byPlayer) =>
    Refuse(byPlayer, "iiex:workbench-top-notvice");

  /// <summary>Whether the stack is one of the lathe's rolls, which lie on the bench top and have no vice route.</summary>
  /// <param name="stack">The stack in hand; null is no roll.</param>
  public bool IsRoll(ItemStack? stack) =>
    stack?.Collectible?.Code is { } code
    && Array.IndexOf(LatheTurnedItemDefinitions.RollCodes, code.Path) >= 0;

  /// <summary>Tells a player holding a roll that it lies on the bench top, in the grid, not in the vice.</summary>
  /// <param name="byPlayer">The player who clicked the vice.</param>
  public void TellRoll(IPlayer byPlayer) =>
    Refuse(byPlayer, "iiex:workbench-top-roll");

  /// <summary>Tells a player holding the vice that it is not fitted while a piece lies on the top.</summary>
  /// <param name="byPlayer">The player who clicked with the vice in hand.</param>
  public void TellViceUnderPiece(IPlayer byPlayer) =>
    Refuse(byPlayer, "iiex:workbench-top-vicefit");

  private string? _jawFor;
  private Cuboidf? _jawBox;

  /// <summary>The piece's boxes as selection boxes of the bench's <c>piece</c> control: the laid piece's while a
  /// piece lies on the top, the vice piece's while the vice holds a blank or a finished part. Whole, in the principal
  /// cell's frame; a piece's box may cross into other cells and past the bench.</summary>
  /// <param name="controlId">The control's id.</param>
  /// <returns>The boxes in voxels of the north frame from the principal cell's min corner for <c>piece</c> while the
  /// vice is fitted and a piece lies on the top or stands in the vice; none otherwise.</returns>
  public IReadOnlyList<Cuboidf> ControlBoxesOf(string controlId) {
    if (controlId != PieceControl || !ViceFitted || Api == null)
      return [];
    ItemStack? piece = PieceInVice
      ? Inventory[OutputSlot].Itemstack
      : Inventory[ViceSlot].Itemstack;
    if (piece?.Collectible == null)
      return [];
    if (!TopLaid)
      return ViceBoxes(piece);
    string key = piece.Collectible.Code.ToString();
    if (_jawFor != key) {
      _jawBox = PieceBox(piece);
      _jawFor = key;
    }
    return _jawBox is { } box ? [Voxels(box)] : [];
  }

  private static Cuboidf Voxels(Cuboidf box) =>
    new(
      box.X1 * 16f,
      box.Y1 * 16f,
      box.Z1 * 16f,
      box.X2 * 16f,
      box.Y2 * 16f,
      box.Z2 * 16f
    );

  private string? _viceFor;
  private IReadOnlyList<Cuboidf> _viceBoxes = [];

  // The vice piece's boxes: the route's own when it declares them, else the piece's bounds under its pose.
  private IReadOnlyList<Cuboidf> ViceBoxes(ItemStack piece) {
    string key = $"{piece.Collectible.Code}|{_runName}|{PieceInVice}";
    if (_viceFor == key)
      return _viceBoxes;
    IReadOnlyList<Cuboidf> boxes = [];
    ResolvedJob? route = ViceRoute();
    if (ViceRoutes.Boxes(route, PieceInVice) is { } declared)
      boxes = declared;
    else if (
      ViceRoutes.PlaceOf(route) != BenchDrawing.AtTop
      && BenchPiece.Bounds(Api!, piece) is { } bounds
    )
      boxes =
      [
        Voxels(
          BenchDrawing.PosedBox(
            bounds.Min,
            bounds.Max,
            ViceMatrix(route, PieceInVice, bounds.Min, bounds.Max, 0f)
          )
        ),
      ];
    _viceBoxes = boxes;
    _viceFor = key;
    return boxes;
  }

  private Cuboidf? PieceBox(ItemStack stack) =>
    Api != null && BenchPiece.Bounds(Api, stack) is { } bounds
      ? BenchDrawing.LaidBox(bounds.Min, bounds.Max)
      : null;

  private void ReindexPiece() {
    if (Api != null)
      FreeCellReach.Refresh(Api.World.BlockAccessor, Pos);
  }

  private void ClaimCells() {
    ReindexPiece();
    ItemStack? piece = PieceInVice
      ? Inventory[OutputSlot].Itemstack
      : Inventory[ViceSlot].Itemstack;
    if (
      Api != null
      && Block is BlockWorkbench bench
      && piece != null
      && PieceBox(piece) is { } box
    )
      bench.ClaimPiece(Api.World, Pos, box);
  }

  /// <summary>Handles a click on the bench body while a top piece lies or a top blank is in hand: a blank is
  /// laid, or its picker opened on the client when several routes take it, an empty hand takes the piece, a tool
  /// works its step. Server-side for the laying and taking.</summary>
  /// <param name="byPlayer">The clicking player; sneaking leaves the click to the window.</param>
  /// <returns>True when the click was the top's; false leaves it to the bench's other handlers.</returns>
  public bool AtTop(IPlayer byPlayer) {
    if (byPlayer.Entity.Controls.ShiftKey)
      return false;
    ItemStack? held = byPlayer.Entity.RightHandItemSlot?.Itemstack;
    if (TopLaid) {
      if (held == null) {
        ControlPress.Take(byPlayer, Pos);
        Pull(byPlayer);
      } else
        BeginWork(byPlayer);
      return true;
    }
    if (!LaysOnTop(held))
      return false;
    if (NeedsPick(held))
      OpenPicker(held!, ViceRoutes.Offered(Api!.World, held));
    else
      Lay(byPlayer);
    return true;
  }

  /// <summary>Whether bits or mill scale lie on a bench whose vice and top hold nothing: what a player could not
  /// receive with the part or the blank.</summary>
  internal bool ByproductsLeft =>
    !ViceLoaded && (!Inventory[BitsSlot].Empty || !Inventory[ScaleSlot].Empty);

  /// <summary>Takes what the vice holds to the player: the finished part with its bits, the blank as it
  /// stands, or the bits and scale left behind by an earlier take. What the player cannot receive stays.
  /// Server-side.</summary>
  /// <param name="byPlayer">The player whose hand is empty.</param>
  /// <returns>True when the vice held something to take.</returns>
  public bool Pull(IPlayer byPlayer) {
    if (Api?.Side != EnumAppSide.Server || !(ViceLoaded || ByproductsLeft))
      return false;
    if (ByproductsLeft) {
      Give(byPlayer, BitsSlot);
      Give(byPlayer, ScaleSlot);
      return true;
    }

    if (PieceInVice) {
      Give(byPlayer, OutputSlot);
      Give(byPlayer, BitsSlot);
      Give(byPlayer, ScaleSlot);
      PieceInVice = !Inventory[OutputSlot].Empty;
    } else {
      KeepWork();
      Give(byPlayer, ViceSlot);
      Give(byPlayer, BitsSlot);
      Give(byPlayer, ScaleSlot);
      if (Inventory[ViceSlot].Empty)
        Rewind();
    }
    if (!ViceLoaded)
      FreeVice(opens: true);
    return true;
  }

  // Writes the run's step, progress and route on the half worked blank, so it leaves the bench with them.
  private void KeepWork() {
    ITreeAttribute? kept = Inventory[ViceSlot].Itemstack?.Attributes;
    WorkProgress.Clear(kept);
    if (_step > 0 || _within > 0) {
      kept?.SetInt(WorkProgress.StepKey, _step);
      kept?.SetFloat(WorkProgress.WithinKey, _within);
      kept?.SetString(WorkProgress.RouteKey, _runName);
    }
  }

  private void FreeVice(bool opens = false) {
    if (ViceLoaded)
      return;
    if (TopLaid) {
      TopLaid = false;
      if (Block is BlockWorkbench bench && Api != null)
        bench.ReleasePiece(Api.World, Pos);
      ReindexPiece();
      MarkDirty();
    } else if (opens)
      SetViceOpen(true);
  }

  /// <summary>Whether a right-click begins a step: the grid is laid for a sequence, the player is not
  /// sneaking and the hands hold the current step's tools. On the server it also starts the run of the laid
  /// recipe when none runs.</summary>
  /// <param name="byPlayer">The clicking player.</param>
  /// <returns>True when a step begins; the click then neither opens nor closes the window, and neither does
  /// a wrong-tool refusal, which sends the step line, leaves the click to the window. False too, with that hold
  /// left alone, while another player holds a step.</returns>
  public bool BeginWork(IPlayer byPlayer) {
    bool taken = WorkedByAnother(byPlayer);
    if (!taken) {
      _working = false;
      _idle = false;
    }
    if (Api == null || byPlayer.Entity.Controls.ShiftKey)
      return false;

    ResolvedJob? seated = SeatedRoute();
    GridRecipe? recipe = seated == null ? LaidRecipe(byPlayer) : null;
    string? key =
      seated != null ? ViceRoutes.Key(seated) : recipe?.Name?.ToString();
    CraftSequence? sequence =
      seated != null
        ? ViceRoutes.Sequence(seated)
        : CraftSequenceRegistry.Shared.Sequence(Machine, key);
    if (taken) {
      if (
        sequence != null
        && byPlayer is IServerPlayer second
        && StepHeld(
          sequence.Steps[Math.Min(_step, sequence.Steps.Length - 1)],
          byPlayer
        )
      )
        second.SendIngameError(
          StepLineCode,
          Lang.GetL(second.LanguageCode, "iiex:workbench-busy")
        );
      return false;
    }
    if ((seated == null && recipe == null) || sequence == null) {
      Rewind();
      if (
        seated == null
        && recipe == null
        && byPlayer.Entity.RightHandItemSlot?.Itemstack != null
        && byPlayer is IServerPlayer mixed
      )
        TellMixed(mixed);
      return false;
    }

    if (OutputShown && !Inventory[OutputSlot].Empty) {
      TellOutputFull(byPlayer);
      return false;
    }

    if (Api.Side == EnumAppSide.Server) {
      _orders ??= Orders(Api.World);
      CraftOrder order = Worked(
        seated != null
          ? _orders.First(o => o.Grid == null && o.Recipe == key)
          : _orders.First(o => ReferenceEquals(o.Grid, recipe))
      );
      int shift = seated != null ? 0 : Shift(recipe!, order);
      bool sameRun =
        seated != null
          ? _runRecipe == null && ReferenceEquals(_runJob?.Job, seated.Job)
          : _runJob == null && ReferenceEquals(_runRecipe, recipe);
      if (!sameRun || _runShift != shift) {
        _runOffset =
          seated != null ? Math.Min(_step, sequence.Steps.Length - 1) : 0;
        _runBase = seated != null ? _within : 0f;
        if (seated != null)
          KeyPick(Inventory[ViceSlot].Itemstack!, key!);
        CraftStep[] rest = sequence.Steps[_runOffset..];
        if (_runBase > 0f)
          rest[0] = Remaining(rest[0], _runBase);
        _run = new CraftSequenceRun(
          _runOffset > 0 || _runBase > 0f
            ? sequence with {
              Steps = rest,
            }
            : sequence,
          Shifted(order, shift),
          [.. Inventory],
          Api.World.Rand
        );
        _runRecipe = recipe;
        _runJob = seated;
        _runShift = shift;
        SyncRun(
          key ?? "",
          seated == null ? 0 : _step,
          seated == null ? 0f : _within
        );
      }
    }

    _lastUsed = 0f;
    _clientSwings = 0;
    _clientStep = _step;
    _workerUid = byPlayer.PlayerUID;
    _lastFrameMs = Api.World.ElapsedMilliseconds;
    _told = false;
    CraftStep current = sequence.Steps[
      Math.Min(_step, sequence.Steps.Length - 1)
    ];
    _working = StepHeld(current, byPlayer);
    if (!_working && byPlayer is IServerPlayer wrong)
      wrong.SendIngameError(
        StepLineCode,
        Lang.GetL(
          wrong.LanguageCode,
          "iiex:workbench-wrongtool",
          ToolNames(current, wrong.LanguageCode)
        )
      );
    return _working;
  }

  // A picked blank's order asks for the pick by the route's job id, and an older save wrote it by an alias.
  private static void KeyPick(ItemStack blank, string key) {
    if (WorkProgress.Route(blank.Attributes) != null)
      blank.Attributes.SetString(WorkProgress.RouteKey, key);
  }

  /// <summary>How many slots right of the grid's first the player laid <paramref name="recipe"/>'s bill: the
  /// matcher takes a pattern anywhere in the grid, and an order lists it at the top left.</summary>
  private int Shift(GridRecipe recipe, CraftOrder order) {
    if (recipe.Shapeless)
      return 0;
    for (int row = 0; row <= GridHeight - recipe.Height; row++)
      for (int col = 0; col <= GridWidth - recipe.Width; col++) {
        int shift = (row * GridWidth) + col;
        if (
          order
            .Inputs.Where(i => i.Slot < GridSlots)
            .All(i =>
              Inventory[i.Slot + shift].Itemstack is { } stack
              && stack.StackSize >= i.Ingredient.Quantity
              && i.Ingredient.SatisfiesAsIngredient(stack)
            )
        )
          return shift;
      }
    return 0;
  }

  // The run writes back every output slot as it stood before the blank was consumed, so the blank's own slot is
  // never one of them.
  private static CraftOrder Worked(CraftOrder order) =>
    order with {
      OutputSlots = [.. order.OutputSlots.Where(s => s != ViceSlot)],
    };

  private static CraftOrder Shifted(CraftOrder order, int shift) =>
    shift == 0
      ? order
      : order with {
        Inputs =
        [
          .. order.Inputs.Select(i =>
            i.Slot < GridSlots ? i with { Slot = i.Slot + shift } : i
          ),
        ],
      };

  private bool WorkedByAnother(IPlayer player) =>
    _working
    && !_idle
    && _workerUid != player.PlayerUID
    && Api.World.ElapsedMilliseconds - _lastFrameMs <= HoldGapMs;

  /// <summary>Ends the hold as <see cref="EndWork()"/> does when <paramref name="byPlayer"/> is the one who began it;
  /// another player's release does nothing.</summary>
  public void EndWork(IPlayer byPlayer) {
    if (byPlayer.PlayerUID == _workerUid)
      EndWork();
  }

  /// <summary>Ends the hold <see cref="BeginWork"/> began, so later frames of any other click work no step.</summary>
  public void EndWork() {
    _working = false;
    _idle = false;
    _run?.Release(_effects);
    StopSwing();
  }

  private void StopSwing() {
    if (_clientPlaying != null && _clientHolder != null)
      Effects(_clientHolder).StopAnimation(_clientPlaying);
    _clientPlaying = null;
    _clientHolder = null;
  }

  private void OnWorkerSlotChanged(
    IServerPlayer player,
    ActiveSlotChangeEventArgs change
  ) {
    if (_workerUid != null && player.PlayerUID == _workerUid)
      EndWork();
  }

  private void Detach() {
    if (Api is ICoreServerAPI sapi)
      sapi.Event.AfterActiveSlotChanged -= OnWorkerSlotChanged;
    EndWatch();
  }

  private void EndWatch() {
    if (_clientWatch != 0)
      Api?.Event.UnregisterGameTickListener(_clientWatch);
    _clientWatch = 0;
    _watchCode = null;
    _watchHolder = null;
    _watchLingerMs = 0f;
  }

  // Runs on the holder's client. Vanilla stops a held-use animation when HandUse leaves BlockInteract; a block's
  // own stroke is ours to stop, unless a hold at another block now owns the clip.
  private void Watch(float dt) {
    if (_watchHolder is not { } holder || _watchCode is not { } code) {
      EndWatch();
      return;
    }
    EntityControls controls = holder.Controls;
    if (
      controls.HandUse == EnumHandInteract.BlockInteract
      && controls.HandUsingBlockSel is { } sel
    ) {
      if (
        ReferenceEquals(
          BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityWorkbench>(
            Api!.World,
            sel.Position
          ),
          this
        )
      ) {
        _watchLingerMs = 0f;
        return;
      }
      EndWatch();
      return;
    }
    if (
      holder.AnimManager?.ActiveAnimationsByAnimCode.ContainsKey(code) == true
    )
      Effects(holder).StopAnimation(code);
    _watchLingerMs += dt * 1000f;
    if (_watchLingerMs >= WatchLingerMs)
      EndWatch();
  }

  /// <summary>Carries a held right-click one frame on. The server advances the run; a client only keeps
  /// the hold going and swings the holder's own animation. Only a hold that <see cref="BeginWork"/> began works the run.</summary>
  /// <param name="secondsUsed">Seconds since the click began, as the game passes them.</param>
  /// <param name="byPlayer">The holding player.</param>
  /// <returns>False for a player who did not begin the hold, and once the hold can do nothing more: the hands stopped matching, the step finished with
  /// another to follow, or the craft finished and the sequence is not a one-step one, which repeats while held.</returns>
  public bool Work(float secondsUsed, IPlayer byPlayer) {
    if (Api == null)
      return true;
    if (Api.Side != EnumAppSide.Server)
      return Swing(secondsUsed, byPlayer);
    if (byPlayer.PlayerUID != _workerUid)
      return false;
    if (!_working || _run == null || (_runRecipe == null && _runJob == null))
      return false;
    _lastFrameMs = Api.World.ElapsedMilliseconds;
    if (_idle)
      return true;
    string? name =
      _runJob != null ? ViceRoutes.Key(_runJob) : _runRecipe!.Name?.ToString();
    CraftSequence? viceRoute =
      _runJob != null ? ViceRoutes.Sequence(_runJob) : null;
    bool vice = viceRoute != null;
    CraftSequence? sequence =
      viceRoute ?? CraftSequenceRegistry.Shared.Sequence(Machine, name);

    if (!OutputShown && !PieceInVice && Give(byPlayer))
      MarkDirty();

    float dt = secondsUsed - _lastUsed;
    _lastUsed = secondsUsed;
    _effects = Effects(byPlayer.Entity);
    int stepBefore = _runOffset + _run.Step;
    bool goes;
    CraftSequenceProgress progress;
    if (vice)
      progress = ViceWork.Hold(
        _run,
        Api.World,
        dt,
        byPlayer.Entity.RightHandItemSlot,
        byPlayer.Entity.LeftHandItemSlot,
        _effects,
        out goes
      );
    else {
      progress = _run.Hold(
        Api.World,
        dt,
        byPlayer.Entity.RightHandItemSlot,
        byPlayer.Entity.LeftHandItemSlot,
        ViceOpen,
        _effects
      );
      goes =
        progress
          is CraftSequenceProgress.Working
            or CraftSequenceProgress.WaitingForOutput
            or CraftSequenceProgress.WaitingForVice;
    }
    int step =
      progress == CraftSequenceProgress.Crafted ? 0 : _runOffset + _run.Step;
    if (vice)
      SyncWithin(sequence!.Steps[stepBefore], step, progress);
    else
      SyncRun(_runName, step);
    if (vice && progress == CraftSequenceProgress.Idle) {
      _run = null;
      _runRecipe = null;
      _runJob = null;
    }
    if (
      vice
      && progress
        is CraftSequenceProgress.StepDone
          or CraftSequenceProgress.Crafted
      && sequence!.Steps[stepBefore].Offhand != null
      && byPlayer.Entity.LeftHandItemSlot
        is { Itemstack.Collectible.Durability: <= 0 } offhand
    ) {
      offhand.TakeOut(1);
      offhand.MarkDirty();
    }
    if (progress == CraftSequenceProgress.Crafted) {
      if (vice) {
        if (!Continue(_runJob))
          PieceInVice = true;
        if (TopLaid)
          ClaimCells();
        MarkDirty();
      } else {
        OutputShown = sequence?.Steps.Length > 1;
        if (!OutputShown)
          Give(byPlayer);
      }
    }
    if (byPlayer is IServerPlayer told)
      Tell(told, progress, sequence);
    bool holds =
      goes
      || (
        progress == CraftSequenceProgress.Crafted
        && !vice
        && sequence?.Steps.Length == 1
      );
    _idle =
      !holds
      && progress
        is CraftSequenceProgress.StepDone
          or CraftSequenceProgress.Crafted;
    return holds || _idle;
  }

  // Records where the held frame left the vice blank's route: the step reached and how far into it. A new
  // percent or hit marks the bench dirty; a frame that moved neither does not.
  private void SyncWithin(
    CraftStep real,
    int step,
    CraftSequenceProgress progress
  ) {
    float within = _within;
    if (
      progress
      is CraftSequenceProgress.Working
        or CraftSequenceProgress.WaitingForOutput
    )
      within =
        (_run!.Step == 0 ? _runBase : 0f)
        + (_run.Current.Hits > 0 ? _run.Struck : _run.Held);
    else if (progress != CraftSequenceProgress.Idle)
      within = 0f;
    if (
      step == _step
      && ViceProgressText.Shown(real, within)
        == ViceProgressText.Shown(real, _within)
    )
      _within = within;
    else
      SyncRun(_runName, step, within);
  }

  private static CraftStep Remaining(CraftStep step, float within) =>
    step.Hits > 0
      ? step with {
        Hits = Math.Max(1, step.Hits - (int)within),
      }
      : step with {
        Seconds = Math.Max(0.01f, step.Seconds - within),
      };

  // Moves the finished part into the vice as the blank of the route it feeds, when exactly one route takes it
  // and that route is worked in the same place.
  private bool Continue(ResolvedJob? made) {
    if (
      Api == null
      || Inventory[OutputSlot].Itemstack is not { StackSize: 1 } part
    )
      return false;
    IReadOnlyList<ResolvedJob> next = ViceRoutes.Offered(Api.World, part);
    if (
      next.Count != 1
      || ViceRoutes.PlaceOf(next[0]) != ViceRoutes.PlaceOf(made)
    )
      return false;
    Inventory[ViceSlot].Itemstack = part;
    Inventory[OutputSlot].Itemstack = null;
    _run = null;
    _runRecipe = null;
    _runJob = null;
    SyncRun(ViceRoutes.Key(next[0]) ?? "", 0);
    return true;
  }

  private void Tell(
    IServerPlayer player,
    CraftSequenceProgress progress,
    CraftSequence? sequence
  ) {
    if (progress == CraftSequenceProgress.StepDone && sequence != null) {
      CraftStep next = sequence.Steps[
        Math.Min(_step, sequence.Steps.Length - 1)
      ];
      string tools = ToolNames(next, player.LanguageCode);
      ExNotice.Send(
        player,
        StepLineCode,
        next.Help == null
            ? Lang.GetL(player.LanguageCode, "iiex:workbench-wrongtool", tools)
          : next.Hits > 0
            ? Lang.GetL(
              player.LanguageCode,
              "iiex:workbench-next",
              Lang.GetL(player.LanguageCode, next.Help),
              tools,
              next.Hits
            )
          : Lang.GetL(
            player.LanguageCode,
            "iiex:workbench-next-timed",
            Lang.GetL(player.LanguageCode, next.Help),
            tools
          )
      );
    } else if (progress == CraftSequenceProgress.WaitingForOutput && !_told) {
      _told = true;
      player.SendIngameError(
        StepLineCode,
        Lang.GetL(player.LanguageCode, "iiex:workbench-outputfull")
      );
    } else if (
        progress == CraftSequenceProgress.Crafted
        && (
          _runJob?.Output.ResolvedItemStack
          ?? _runRecipe?.Output.ResolvedItemStack
        )
          is { } made
      )
      ExNotice.Send(
        player,
        StepLineCode,
        Lang.GetL(
          player.LanguageCode,
          "iiex:workbench-made",
          made.StackSize,
          made.GetName()
        )
      );
  }

  private void TellMixed(IServerPlayer player) {
    if (MixedBillKey() is { } key)
      player.SendIngameError(StepLineCode, Lang.GetL(player.LanguageCode, key));
  }

  private string ToolNames(CraftStep step, string languageCode) =>
    Api == null ? "" : ToolNames(Api.World, step, languageCode);

  /// <summary>The tools a step is worked with as the bench window names them, a comma between the held tool and the
  /// off-hand one.</summary>
  /// <param name="world">The world the tool items are looked up in.</param>
  /// <param name="step">The step.</param>
  /// <param name="languageCode">The language of the names.</param>
  /// <returns>The names; the bare hands for a tool the step leaves out.</returns>
  public static string ToolNames(
    IWorldAccessor world,
    CraftStep step,
    string languageCode
  ) {
    string Name(string? pattern) {
      if (pattern == null)
        return Lang.GetL(languageCode, "iiex:workbench-barehands");
      string key = "iiex:workbench-tool-" + ToolKind(pattern);
      if (Lang.HasTranslation(key))
        return Lang.GetL(languageCode, key);
      ItemStack? first = WorkbenchPatterns
        .Tools(world, pattern)
        .FirstOrDefault();
      return first?.GetName() ?? pattern;
    }
    return step.Offhand == null
      ? Name(step.Tool)
      : $"{Name(step.Tool)}, {Name(step.Offhand)}";
  }

  private static string ToolKind(string pattern) {
    string path = pattern[(pattern.IndexOf(':') + 1)..];
    int dash = path.IndexOf('-');
    return dash < 0 ? path : path[..dash];
  }

  // The server's animation reaches the holder as the third-person clip; the holder's own client starts the
  // stroke so that first person plays its own.
  private bool Swing(float secondsUsed, IPlayer byPlayer) {
    if (_idle || !_working || LaidSequence(byPlayer) is not { } sequence)
      return true;
    if (_step != _clientStep) {
      StopSwing();
      _idle = true;
      return true;
    }

    CraftStep step = sequence.Steps[Math.Min(_step, sequence.Steps.Length - 1)];
    CraftToolDefault? tool = CraftSequenceRegistry.Shared.ToolDefault(
      byPlayer.Entity.RightHandItemSlot?.Itemstack?.Collectible.Code.ToString()
    );
    string? animation = step.Animation ?? tool?.Animation;
    float stroke = tool?.Stroke ?? CraftToolDefault.DefaultStroke;
    while (animation != null && _clientSwings * stroke <= secondsUsed) {
      Effects(byPlayer.Entity).StartAnimation(animation);
      _clientPlaying = animation;
      _clientHolder = byPlayer.Entity;
      _watchCode = animation;
      _watchHolder = byPlayer.Entity;
      _clientSwings++;
    }
    if (_clientWatch == 0 && _watchCode != null && Api != null)
      _clientWatch = Api.Event.RegisterGameTickListener(Watch, WatchIntervalMs);
    return true;
  }

  /// <summary>The interaction help of the laid sequence's current step: its help line beside the tools it
  /// takes.</summary>
  /// <param name="forPlayer">The looking player.</param>
  /// <returns>The help, or null when the grid is laid for no sequence or the step has no help line.</returns>
  public WorldInteraction? StepHelp(IPlayer forPlayer) {
    if (Api == null || LaidSequence(forPlayer) is not { } sequence)
      return null;
    CraftStep step = sequence.Steps[Math.Min(_step, sequence.Steps.Length - 1)];
    if (step.Help == null)
      return null;

    return new WorldInteraction {
      ActionLangCode = step.Help,
      MouseButton = EnumMouseButton.Right,
      Itemstacks =
      [
        .. new[] { step.Tool, step.Offhand }.SelectMany(pattern =>
          WorkbenchPatterns.Tools(Api.World, pattern)
        ),
      ],
    };
  }

  private static bool StepHeld(CraftStep step, IPlayer byPlayer) {
    ItemStack? active = byPlayer.Entity.RightHandItemSlot?.Itemstack;
    ItemStack? offhand = byPlayer.Entity.LeftHandItemSlot?.Itemstack;
    return (step.Tool == null ? active == null : Held(step.Tool, active))
      && (step.Offhand == null || Held(step.Offhand, offhand));
  }

  private static bool Held(string pattern, ItemStack? stack) =>
    stack != null
    && WildcardUtil.Match(pattern, stack.Collectible.Code.ToString());

  private void Rewind() {
    _run = null;
    _runRecipe = null;
    _runJob = null;
    SyncRun("", 0);
  }

  #endregion

  #region Crafting

  /// <summary>The registry <see cref="Orders"/> reads the vice routes from.</summary>
  protected virtual JobRegistry ViceJobs => JobRegistry.Shared;

  /// <summary>Every loaded grid recipe that fits the 5 x 5 grid, each laid at the grid's top left and pressed
  /// through <see cref="PacketIdCraft"/>, its product handed to the player, or left in <see cref="OutputSlot"/> when the player cannot take it.</summary>
  /// <param name="world">The world whose <c>GridRecipes</c> are listed.</param>
  /// <returns>One order per loaded grid recipe no larger than 5 x 5, in load order. A shaped recipe's ingredients
  /// sit at row-major slots with a stride of 5; a shapeless recipe's pack from slot 0. A recipe keyed to a diagram
  /// lists the diagram first, at <see cref="DiagramSlot"/>. Each order presses packet
  /// 1002 and takes its product from <see cref="OutputSlot"/> 25, where a craft leaves what the player could not
  /// receive. The product is made as <see cref="TryCraft"/>
  /// makes it, through <c>GenerateOutputStack</c>. The vice routes' orders follow, one per job of
  /// <see cref="ViceRoutes"/> in id order; each takes its blank from <see cref="ViceSlot"/> and leaves the part in <see cref="OutputSlot"/> and the byproducts in
  /// <see cref="BitsSlot"/> and <see cref="ScaleSlot"/>; a part that feeds the next route is back in
  /// <see cref="ViceSlot"/> as that route's blank. A blank several routes take is listed with this route picked on
  /// it, as <see cref="SeatPicked"/> writes it.</returns>
  public IReadOnlyList<CraftOrder> Orders(IWorldAccessor world) {
    var orders = new List<CraftOrder>();
    foreach (GridRecipe recipe in world.GridRecipes) {
      if (recipe.Width > GridWidth || recipe.Height > GridHeight)
        continue;
      var inputs = new List<CraftInput>();
      for (int i = 0; i < recipe.ResolvedIngredients!.Length; i++) {
        if (recipe.ResolvedIngredients[i] is not { } ingredient)
          continue;
        int slot = recipe.Shapeless
          ? inputs.Count
          : (i / recipe.Width * GridWidth) + (i % recipe.Width);
        string name = string.IsNullOrEmpty(ingredient.Id)
          ? ingredient.Name ?? ""
          : ingredient.Id;
        inputs.Add(new CraftInput(slot, name, ingredient));
      }
      if (RecipeDiagram.Ingredient(recipe, world) is { } diagram)
        inputs.Insert(0, new CraftInput(DiagramSlot, "diagram", diagram));
      orders.Add(
        new CraftOrder(
          recipe.Name?.ToString(),
          inputs,
          PacketIdCraft,
          null,
          Enumerable.Range(GridSlots, OutputSlots).ToList(),
          recipe.Output!.ResolvedItemStack!.Clone(),
          recipe
        )
      );
    }
    foreach (
      Job job in ViceJobs
        .JobsOf(ViceRoutes.Machine)
        .OrderBy(j => j.Id, StringComparer.Ordinal)
    ) {
      ResolvedJob route = ViceJobs.Resolved(job, world);
      if (route.Output.ResolvedItemStack is not { } product)
        continue;
      orders.Add(
        new CraftOrder(
          job.Id,
          [
            new CraftInput(
              ViceSlot,
              "blank",
              Picked(world, route, route.Piece)
            ),
          ],
          PacketIdCraft,
          null,
          [OutputSlot, BitsSlot, ScaleSlot, ViceSlot],
          product.Clone()
        )
      );
    }
    return orders;
  }

  private static CraftingRecipeIngredient Picked(
    IWorldAccessor world,
    ResolvedJob route,
    CraftingRecipeIngredient blank
  ) {
    if (ViceRoutes.Offered(world, blank.ResolvedItemStack).Count < 2)
      return blank;
    CraftingRecipeIngredient picked = blank.Clone();
    picked.ResolvedItemStack!.Attributes.SetString(
      WorkProgress.RouteKey,
      route.Job.Id
    );
    return picked;
  }

  /// <summary>Crafts once: takes the laid recipe's output, consumes the grid, spends a diagram the recipe
  /// consumes and gives the result to the player, what the player cannot receive staying in the output slot.
  /// Refuses without consuming when the slot has no room for what the player cannot receive or holds a product
  /// the top draws, and refuses a recipe that has a bench sequence, which is worked on the block.</summary>
  public bool TryCraft(IPlayer byPlayer) {
    if (Api == null || Api.Side != EnumAppSide.Server)
      return false;

    GridRecipe? recipe = LaidRecipe(byPlayer);
    if (
      recipe != null
      && CraftSequenceRegistry.Shared.Sequence(Machine, recipe.Name?.ToString())
        != null
    )
      return false;
    if (recipe == null && byPlayer is IServerPlayer mixed)
      TellMixed(mixed);
    if (recipe == null || recipe.Output?.ResolvedItemStack == null)
      return false;
    if (OutputShown && !Inventory[OutputSlot].Empty) {
      TellOutputFull(byPlayer);
      return false;
    }
    Give(byPlayer);

    // Made through a scratch slot: a bench result may fill several output slots.
    ItemSlot[] grid = GridSlotArray;
    var made = new DummySlot();
    recipe.GenerateOutputStack(grid, made);
    ItemStack? output = made.Itemstack;
    if (output == null)
      return false;

    ItemSlot[] outputs = OutputSlotArray;
    if (!Distribute(outputs, output, Api.World, simulate: true))
      return false;
    if (!recipe.ConsumeInput(byPlayer, grid, GridWidth))
      return false;

    if (RecipeDiagram.Consumes(recipe))
      Inventory[DiagramSlot].TakeOut(1);
    Distribute(outputs, output, Api.World, simulate: false);
    OutputShown = false;
    Give(byPlayer);
    MarkDirty();
    return true;
  }

  private static void TellOutputFull(IPlayer player) {
    if (player is IServerPlayer full)
      full.SendIngameError(
        StepLineCode,
        Lang.GetL(full.LanguageCode, "iiex:workbench-outputfull")
      );
  }

  /// <summary>Hands the output slot's stack to a player's inventory as far as it fits; what does not fit
  /// stays in the slot. Server-side.</summary>
  /// <param name="player">The working player.</param>
  /// <returns>True when any of the stack moved.</returns>
  private bool Give(IPlayer player, int index = OutputSlot) {
    ItemSlot slot = Inventory[index];
    if (slot.Itemstack is not { } held)
      return false;
    int before = held.StackSize;
    if (player.InventoryManager.Give(held))
      slot.Itemstack = null;
    if (held.StackSize == before)
      return false;
    slot.MarkDirty();
    return true;
  }

  /// <summary>Spreads <paramref name="stack"/> across <paramref name="outputs"/>, filling partial
  /// stacks before empty slots. Returns whether it all fit.</summary>
  /// <param name="simulate">When true, writes nothing.</param>
  public static bool Distribute(
    ItemSlot[] outputs,
    ItemStack stack,
    IWorldAccessor world,
    bool simulate
  ) {
    int remaining = stack.StackSize;
    int cap = Math.Max(1, stack.Collectible.MaxStackSize);

    // Partial stacks first, then empty slots.
    foreach (ItemSlot slot in outputs) {
      if (remaining <= 0)
        break;
      if (slot.Itemstack == null || !Mergeable(slot.Itemstack, stack, world))
        continue;

      int room = cap - slot.Itemstack.StackSize;
      if (room <= 0)
        continue;

      int put = Math.Min(room, remaining);
      remaining -= put;
      if (simulate)
        continue;
      slot.Itemstack.StackSize += put;
      slot.MarkDirty();
    }

    foreach (ItemSlot slot in outputs) {
      if (remaining <= 0)
        break;
      if (slot.Itemstack != null)
        continue;

      int put = Math.Min(cap, remaining);
      remaining -= put;
      if (simulate)
        continue;
      ItemStack placed = stack.Clone();
      placed.StackSize = put;
      slot.Itemstack = placed;
      slot.MarkDirty();
    }

    return remaining <= 0;
  }

  /// <summary>Whether an output stack can be topped up with <paramref name="incoming"/>: the same item,
  /// with equal attributes bar the ones the game ignores when merging stacks.</summary>
  private static bool Mergeable(
    ItemStack held,
    ItemStack incoming,
    IWorldAccessor world
  ) =>
    held.Collectible == incoming.Collectible
    && held.Attributes.Equals(
      world,
      incoming.Attributes,
      GlobalConstants.IgnoredStackAttributes
    );

  #endregion
}
