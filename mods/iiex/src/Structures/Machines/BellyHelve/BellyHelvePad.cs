using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Metals;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Machines.BellyHelve;

/// <summary>What the work on the belly helve's pad is. The number is saved; a saved 3 is <see cref="Break"/>.</summary>
public enum PadWork {
  None,

  /// <summary>Metal moved into a form.</summary>
  Pile,

  /// <summary>Metal shed in chunks.</summary>
  Break,
}

/// <summary>Why a pad would not take a piece.</summary>
public enum PadRefusal {
  /// <summary>Nothing: the piece was laid.</summary>
  None,

  /// <summary>The pad already holds work.</summary>
  Full,

  /// <summary>A piece under the heat its job needs.</summary>
  Cold,

  /// <summary>A piece the pad takes in no state.</summary>
  Wrong,
}

/// <summary>The form a piece is beaten into, read from its job at the first blow: <see cref="Other"/> for a product
/// that is none of a bloom, an ingot, a plate and a rod.</summary>
public enum PadForm {
  None,
  Bloom,
  Ingot,
  Plate,
  Rod,
  Other,
}

/// <summary>The work on the belly helve's anvil pad and what each blow does to it. What the pad takes is the jobs of
/// <see cref="PadworkSchema.MachineKey"/>. Every step moves or sheds one voxel, so metal is never made or destroyed.</summary>
/// <param name="world">The world the laid stacks and their temperatures belong to.</param>
/// <param name="jobs">The jobs read; <see cref="JobRegistry.Shared"/> when null.</param>
public sealed class BellyHelvePad(
  IWorldAccessor world,
  JobRegistry? jobs = null
) {
  private const byte Metal = (byte)EnumVoxelMaterial.Metal;
  private const byte Slag = (byte)EnumVoxelMaterial.Slag;

  // Metal units one voxel of the pad stands for.
  private const float VoxelUnits = 2.5f;

  private readonly List<(string Code, int Count)> _drops = [];
  private float _remainder;
  private bool _finished;
  private bool _struck;
  private int _pileGrade = 1;
  private PadJob? _job;
  private Payout? _payout;

  // What a broken piece pays, kept with the work for a piece whose job is gone. Laid and Chunk are in voxels.
  private sealed record Payout(int Laid, int Chunk, string Product);

  /// <summary>Item code of what was laid; null on an empty pad.</summary>
  public string? Laid { get; private set; }

  // Null also where the job no longer does the work saved.
  private PadJob? Job =>
    (_job ??= PadJob.For(jobs ?? JobRegistry.Shared, Laid)) is { } job
    && KindOf(job) == Kind
      ? job
      : null;

  private static PadWork KindOf(PadJob job) =>
    job.Form != null ? PadWork.Pile : PadWork.Break;

  /// <summary>The 16 x 6 x 16 voxel grid of the work, as the anvil's own.</summary>
  public byte[,,] Voxels { get; private set; } = new byte[16, 6, 16];

  /// <summary>What lies on the pad.</summary>
  public PadWork Kind { get; private set; }

  /// <summary>Puddled balls on the pad, at most <see cref="Shingling.BallsPerPad"/>; zero for anything else.</summary>
  public int Balls { get; private set; }

  /// <summary>Blooms on the pad: the count its pile holds (<see cref="Shingling.BloomsIn"/>), zero for anything else.</summary>
  public int Blooms { get; private set; }

  /// <summary>The form read at the first blow on a pile, otherwise <see cref="PadForm.None"/>.</summary>
  public PadForm Form { get; private set; }

  /// <summary>The work item on the pad, carrying its temperature; null on an empty pad.</summary>
  public ItemStack? Work { get; private set; }

  /// <summary>The work item's temperature (C) in the world's clock now; 0 on an empty pad.</summary>
  public float WorkTemperature =>
    Work is null ? 0f : Work.Collectible.GetTemperature(world, Work);

  /// <summary>Whether unfinished work lies under the heat it needs to be struck.</summary>
  public bool TooCold =>
    !_finished
    && Work != null
    && Job is { } job
    && world.GetItem(new AssetLocation(Laid)) is { } laid
    && HeatNeeded(job, new ItemStack(laid)) is > 0f and var needed
    && WorkTemperature < needed;

  /// <summary>How far the blows have taken the work, in percent: a forged piece's metal in its form against the metal
  /// and slag still to move, a broken one's final chunk against the metal left. Zero before the first blow, an empty
  /// pad and finished work; 99 at most until the work is finished.</summary>
  public int Progress {
    get {
      if (!_struck || _finished || Work == null || Job is not { } job)
        return 0;
      float share =
        Kind == PadWork.Pile
          ? InFormCount() / (float)(MetalCount() + SlagCount())
          : job.Break / (float)MetalCount();
      return Math.Clamp((int)(share * 100f), 0, 99);
    }
  }

  /// <summary>Whether the work is done: the piece is forged to its form, or broken.</summary>
  public bool Finished => _finished;

  /// <summary>The item the finished forged piece is; null until one is finished.</summary>
  public string? PileOutput =>
    !_finished || Kind != PadWork.Pile ? null : Job?.Job.Product.Code;

  /// <summary>Units of metal in <see cref="PileOutput"/>, at 2.5 a voxel of the form; zero until a forged piece is
  /// finished.</summary>
  public int PileUnits =>
    PileOutput != null && Job?.Form is { } form
      ? (int)(form.Voxels * VoxelUnits)
      : 0;

  /// <summary>Lays a piece a job of the pad takes on it, whole.</summary>
  /// <param name="stack">The stack held; one of it is laid.</param>
  /// <returns>False, nothing laid, when the pad is not free for it: anything on a used pad, a piece under its job's
  /// heat, one no job takes, or one whose work item the world lacks.</returns>
  public bool TryLay(ItemStack stack) => TryLay(stack, out _);

  /// <summary>Lays what <see cref="TryLay(ItemStack)"/> lays.</summary>
  /// <param name="stack">The stack held; one of it is laid.</param>
  /// <param name="refusal">Why nothing was laid; <see cref="PadRefusal.None"/> when it was.</param>
  /// <returns>Whether the piece was laid.</returns>
  public bool TryLay(ItemStack stack, out PadRefusal refusal) {
    refusal = PadRefusal.None;
    string code = stack.Collectible.Code.ToString();
    PadJob? job = PadJob.Taking(jobs ?? JobRegistry.Shared, stack.Collectible);
    var (workCode, marker) = WorkItemFor(job, code);
    if (
      job == null
      || world.GetItem(new AssetLocation(workCode)) is not { } item
    ) {
      refusal = PadRefusal.Wrong;
      return false;
    }
    if (Kind != PadWork.None) {
      refusal = PadRefusal.Full;
      return false;
    }
    if (!HotEnough(job, stack)) {
      refusal = PadRefusal.Cold;
      return false;
    }

    Clear();
    Kind = KindOf(job);
    Laid = code;
    _job = job;
    _pileGrade = Grades.Of(stack);
    Work = new ItemStack(item, 1);
    item.SetTemperature(
      world,
      Work,
      stack.Collectible.GetTemperature(world, stack)
    );
    if (marker != null)
      Work.Attributes.SetBool(marker, value: true);

    if (job.IsBall) {
      Shingling.LayBall(Voxels, world.Rand);
      Balls++;
    } else {
      foreach (var (x, y, z) in job.LaidCells)
        Voxels[x, y, z] = Metal;
      Blooms = Shingling.BloomsIn(code);
    }
    return true;
  }

  // The work item that draws the laid piece and holds its heat: a forged piece's is hot-worked, a broken one's cold.
  private static (string Code, string? Marker) WorkItemFor(
    PadJob? job,
    string code
  ) =>
    job?.Form != null ? (Shingling.WorkItemCode, null)
    : code == BlisterBreaking.IngotCode
      ? (BlisterBreaking.WorkItemCode, BlisterBreaking.MarkerKey)
    : (PigBreaking.WorkItemCode, PigBreaking.MarkerKey);

  private bool HotEnough(PadJob job, ItemStack stack) =>
    HeatNeeded(job, stack) is var needed
    && (
      needed <= 0f || stack.Collectible.GetTemperature(world, stack) >= needed
    );

  // The least heat (C) the piece is laid and struck at; 0 for any.
  private float HeatNeeded(PadJob job, ItemStack piece) =>
    job.Job.Needs.Temperature is > 0f and var needed ? needed
    : job.Form != null ? Shingling.HeatNeeded(world, piece)
    : 0f;

  // The arguments of Shingling.ColdCode's text for a piece refused as cold.
  internal object[] ColdArgs(ItemStack stack) =>
    PadJob
      .For(jobs ?? JobRegistry.Shared, stack.Collectible.Code.ToString())
      ?.Job.Needs.Temperature
      is > 0f
        and var needed
      ?
      [
        (int)Math.Floor(stack.Collectible.GetTemperature(world, stack)),
        (int)Math.Ceiling(needed),
      ]
      : Shingling.ColdArgs(world, stack);

  /// <summary>Whether the pad can be laid on: it is empty.</summary>
  public bool HasRoom => Kind == PadWork.None;

  /// <summary>Whether <see cref="TakeOff"/> gives the player something: a forged piece, finished or not, and a piece
  /// to be broken that no blow has yet landed on. One already being broken has shed its chunks, unless its job is gone
  /// and no chunk of it was paid on terms the pad saved.</summary>
  public bool HasTakeable =>
    Kind switch {
      PadWork.Pile => true,
      PadWork.Break => !_struck || Job == null && Unpaid,
      _ => false,
    };

  /// <summary>Whether a struck piece lies on the pad with no job left to work it: its file is gone, or does other work
  /// with it now, and its item still exists.</summary>
  public bool Orphaned =>
    _struck
    && Kind != PadWork.None
    && Job == null
    && Laid != null
    && world.GetItem(new AssetLocation(Laid)) != null;

  // True also for a pad saved without its terms, which is given back whole as laid.
  private bool Unpaid =>
    _payout is not { } p
    || (p.Laid - MetalCount()) * VoxelUnits - _remainder <= 0f;

  /// <summary>Takes the pad's work off it and empties the pad: the finished piece's output, otherwise what was laid,
  /// whole, at the work's temperature and the grade it came in. A piece already being broken gives nothing. A struck
  /// piece with no job that cannot be given whole is left on the pad, for <see cref="Salvage"/>.</summary>
  /// <returns>The stacks to hand back; empty on an empty pad.</returns>
  public IReadOnlyList<ItemStack> TakeOff() {
    var stacks = new List<ItemStack>();
    if (_struck && Job == null && !(Orphaned && HasTakeable))
      return stacks;
    if (Work != null) {
      float temperature = Work.Collectible.GetTemperature(world, Work);
      if (PileOutput is { } output)
        Hand(
          stacks,
          output,
          Job!.Job.Product.Quantity,
          temperature,
          Job.RaisesGrade ? _pileGrade + 1 : 1
        );
      else if (HasTakeable && Laid != null)
        Hand(stacks, Laid, Math.Max(1, Balls), temperature, _pileGrade);
    }
    Clear();
    return stacks;
  }

  /// <summary>Pays out the metal left on a piece the blows have begun to break, as what it would shed, and takes it
  /// off the pad. A pad with any other work, or with a piece no blow has struck, gives nothing and is left as it
  /// is. A piece whose job is gone pays as its job did at the last blow, and nothing before a whole chunk has come off
  /// it or when the pad was saved without those terms.</summary>
  /// <returns>Item codes with counts, whole chunks and byproducts, with what the breaking had shed and not yet handed
  /// over; empty when there is nothing to salvage.</returns>
  public IReadOnlyList<(string Code, int Count)> Salvage() {
    if (Kind != PadWork.Break || !_struck)
      return [];
    Payout? terms =
      Job is { } job ? PayoutOf(job)
      : Unpaid ? null
      : _payout;
    if (terms == null)
      return [];
    Pay(terms, MetalCount());
    IReadOnlyList<(string Code, int Count)> paid = TakeDrops();
    Clear();
    return paid;
  }

  private void Hand(
    List<ItemStack> stacks,
    string code,
    int count,
    float temperature,
    int grade = 1
  ) {
    if (count < 1 || world.GetItem(new AssetLocation(code)) is not { } item)
      return;
    var stack = new ItemStack(item, count);
    Grades.Set(stack, grade);
    item.SetTemperature(world, stack, temperature);
    stacks.Add(stack);
  }

  /// <summary>Writes the pad's state into <paramref name="tree"/>: what lies on it, the counts and form that decide its
  /// job, the voxels and the work item with its temperature. Blows' pending drops are not kept.</summary>
  /// <param name="tree">The tree to write into.</param>
  public void Save(ITreeAttribute tree) {
    tree.SetInt(KindKey, (int)Kind);
    tree.SetInt(BallsKey, Balls);
    tree.SetInt(BloomsKey, Blooms);
    tree.SetInt(FormKey, (int)Form);
    tree.SetBool(FinishedKey, _finished);
    tree.SetBool(StruckKey, _struck);
    tree.SetInt(PileGradeKey, _pileGrade);
    if (Laid != null)
      tree.SetString(PileCodeKey, Laid);
    tree.SetFloat(RemainderKey, _remainder);
    if (_payout is { } payout) {
      tree.SetInt(PayLaidKey, payout.Laid);
      tree.SetInt(PayChunkKey, payout.Chunk);
      tree.SetString(PayProductKey, payout.Product);
    }
    var flat = new byte[Voxels.Length];
    Buffer.BlockCopy(Voxels, 0, flat, 0, flat.Length);
    tree.SetBytes(VoxelsKey, flat);
    if (Work != null)
      tree.SetItemstack(WorkKey, Work.Clone());
  }

  /// <summary>Reads the state <see cref="Save"/> wrote. A tree lacking a key leaves the pad as an empty pad has it,
  /// but for work saved without its piece's code, which is read from the bloom count
  /// (<see cref="Shingling.BloomPileCode"/>), else from the saved kind.</summary>
  /// <param name="tree">The tree written by <see cref="Save"/>.</param>
  public void Load(ITreeAttribute tree) {
    Clear();
    int kind = tree.GetInt(KindKey);
    Kind = (PadWork)Math.Min(kind, (int)PadWork.Break);
    Balls = tree.GetInt(BallsKey);
    Blooms = tree.GetInt(BloomsKey);
    Form = (PadForm)tree.GetInt(FormKey);
    _finished = tree.GetBool(FinishedKey);
    _struck = tree.GetBool(StruckKey);
    _pileGrade = tree.GetInt(PileGradeKey, 1);
    Laid = tree.GetString(PileCodeKey) ?? LaidByKind(kind, Blooms);
    _remainder = tree.GetFloat(RemainderKey);
    if (tree.GetString(PayProductKey) is { } product)
      _payout = new(tree.GetInt(PayLaidKey), tree.GetInt(PayChunkKey), product);
    if (tree.GetBytes(VoxelsKey) is { } flat && flat.Length == Voxels.Length)
      Buffer.BlockCopy(flat, 0, Voxels, 0, flat.Length);
    Work = tree.GetResolvedStack(WorkKey, world);
  }

  // The piece of a pad saved without its code; 2 and 3 are the saved numbers of a pig and a blister ingot.
  private static string? LaidByKind(int kind, int blooms) =>
    kind switch {
      (int)PadWork.None => null,
      2 => $"iiex:{ItemPig.Code}",
      3 => BlisterBreaking.IngotCode,
      _ => blooms > 0
        ? Shingling.BloomPileCode(blooms)
        : $"iiex:{WroughtBallItemDefinitions.Code}",
    };

  /// <summary>Records the id of the piece on the pad for a schematic.</summary>
  /// <param name="blockIdMapping">Block ids to add to.</param>
  /// <param name="itemIdMapping">Item ids to add to.</param>
  public void StoreMapping(
    Dictionary<int, AssetLocation> blockIdMapping,
    Dictionary<int, AssetLocation> itemIdMapping
  ) =>
    Work?.Collectible?.OnStoreCollectibleMappings(
      world,
      new DummySlot(Work),
      blockIdMapping,
      itemIdMapping
    );

  /// <summary>Maps the piece on the pad, and what it holds, to this world's item ids after a schematic paste. A
  /// piece this world lacks is dropped and the pad emptied.</summary>
  /// <param name="oldBlockIdMapping">Block ids as the schematic stored them.</param>
  /// <param name="oldItemIdMapping">Item ids as the schematic stored them.</param>
  /// <param name="resolveImports">The paste's own flag, handed to the piece's collectible.</param>
  public void LoadMapping(
    Dictionary<int, AssetLocation> oldBlockIdMapping,
    Dictionary<int, AssetLocation> oldItemIdMapping,
    bool resolveImports
  ) {
    if (Work == null)
      return;
    if (!Work.FixMapping(oldBlockIdMapping, oldItemIdMapping, world)) {
      Clear();
      return;
    }
    Work.Collectible?.OnLoadCollectibleMappings(
      world,
      new DummySlot(Work),
      oldBlockIdMapping,
      oldItemIdMapping,
      resolveImports
    );
  }

  private const string KindKey = "kind";
  private const string BallsKey = "balls";
  private const string BloomsKey = "blooms";
  private const string FormKey = "form";
  private const string FinishedKey = "finished";
  private const string StruckKey = "struck";
  private const string PileGradeKey = "pileGrade";
  private const string PileCodeKey = "pileCode";
  private const string RemainderKey = "remainder";
  private const string VoxelsKey = "voxels";
  private const string WorkKey = "work";
  private const string PayLaidKey = "payLaid";
  private const string PayChunkKey = "payChunk";
  private const string PayProductKey = "payProduct";

  /// <summary>Takes the pad's work off it, whole or part-worked, leaving it empty.</summary>
  public void Clear() {
    Voxels = new byte[16, 6, 16];
    Kind = PadWork.None;
    Balls = 0;
    Blooms = 0;
    Form = PadForm.None;
    Work = null;
    _remainder = 0;
    _finished = false;
    _struck = false;
    _pileGrade = 1;
    Laid = null;
    _job = null;
    _payout = null;
  }

  /// <summary>Takes what the breaking has shed since the last call.</summary>
  /// <returns>Item codes with counts, whole chunks and byproducts.</returns>
  public IReadOnlyList<(string Code, int Count)> TakeDrops() {
    var taken = _drops.ToArray();
    _drops.Clear();
    return taken;
  }

  /// <summary>Lands blows' worth of steps on the work. The first step on a forged piece reads its form. Work that
  /// cannot be struck at its temperature or whose job is gone, an empty pad and finished work take no step.</summary>
  /// <param name="steps">Steps to take: two a blow of the belly helve.</param>
  /// <returns>The steps taken; fewer than <paramref name="steps"/> when the work finishes or cannot go on.</returns>
  public int Strike(int steps) {
    if (Work == null || _finished || TooCold || Job is not { } job)
      return 0;
    if (Kind == PadWork.Pile && Form == PadForm.None)
      Form = FormOf(job);
    if (Kind == PadWork.Break)
      _payout = PayoutOf(job);

    int taken = 0;
    while (taken < steps && !_finished) {
      if (!Step())
        break;
      _struck = true;
      taken++;
      Settle();
    }
    return taken;
  }

  private static PadForm FormOf(PadJob job) =>
    job.Job.Product.Code switch {
      Shingling.BloomCode => PadForm.Bloom,
      Shingling.IngotCode => PadForm.Ingot,
      Shingling.RodCode => PadForm.Rod,
      Shingling.PlateCode => PadForm.Plate,
      _ => PadForm.Other,
    };

  private Shingling.FormBox Box => Job!.Form!.Value;

  private bool Step() =>
    Kind switch {
      PadWork.Pile => ClearSlag() || MoveMetal(),
      PadWork.Break => Shed(Job!.Break, () => Pay(PayoutOf(Job!), 1)),
      _ => false,
    };

  private void Settle() {
    switch (Kind) {
      case PadWork.Pile:
        _finished = !HasSlag() && !HasMetalOutsideForm();
        break;
      case PadWork.Break when MetalCount() == Job!.Break:
        if (Job.Job.Byproducts is [var by])
          Drop(by.Code, by.Quantity);
        else
          Pay(PayoutOf(Job), Job.Break);
        Finish();
        break;
    }
  }

  private static Payout PayoutOf(PadJob job) =>
    new(
      job.IsBall ? Shingling.BallVoxels : job.LaidCells.Count(),
      job.Break,
      job.Job.Product.Code
    );

  // Adds the metal of the voxels to the remainder and drops the whole chunks in it.
  private void Pay(Payout terms, int voxels) {
    float chunk = terms.Chunk * VoxelUnits;
    _remainder += voxels * VoxelUnits;
    int chunks = (int)(_remainder / chunk);
    _remainder -= chunks * chunk;
    Drop(terms.Product, chunks);
  }

  private void Finish() {
    Voxels = new byte[16, 6, 16];
    _finished = true;
  }

  private void Drop(string code, int count) {
    if (count <= 0)
      return;
    _drops.Add((code, count));
    if (Work != null)
      _dropTemperature = Work.Collectible.GetTemperature(world, Work);
  }

  // The work's heat when it last shed; what the drops not yet taken leave at.
  private float _dropTemperature;

  /// <summary>A stack of what the breaking shed, at the heat the work had when it last shed.</summary>
  /// <param name="item">The dropped item.</param>
  /// <param name="count">How many.</param>
  public ItemStack DropStack(Item item, int count) {
    var stack = new ItemStack(item, count);
    StockHeat.Set(world, stack, _dropTemperature);
    return stack;
  }

  private bool Shed(int keep, System.Action pay) {
    if (MetalCount() <= keep)
      return false;
    for (int x = 15; x >= 0; x--)
      for (int y = 5; y >= 0; y--)
        for (int z = 15; z >= 0; z--)
          if (Voxels[x, y, z] == Metal) {
            Voxels[x, y, z] = 0;
            pay();
            return true;
          }
    return false;
  }

  // Takes the highest slag voxel whose removal leaves every voxel joined to layer 0; a pad saved with slag already
  // floating falls back to the highest slag voxel.
  private bool ClearSlag() {
    for (int y = 5; y >= 0; y--)
      for (int x = 0; x < 16; x++)
        for (int z = 0; z < 16; z++)
          if (Voxels[x, y, z] == Slag) {
            Voxels[x, y, z] = 0;
            if (Shingling.AllJoinedToBase(Voxels))
              return true;
            Voxels[x, y, z] = Slag;
          }
    for (int y = 5; y >= 0; y--)
      for (int x = 0; x < 16; x++)
        for (int z = 0; z < 16; z++)
          if (Voxels[x, y, z] == Slag) {
            Voxels[x, y, z] = 0;
            return true;
          }
    return false;
  }

  private bool MoveMetal() {
    Shingling.FormBox box = Box;
    for (int y = 5; y >= 0; y--)
      for (int x = 0; x < 16; x++)
        for (int z = 0; z < 16; z++) {
          if (Voxels[x, y, z] != Metal || box.Contains(x, y, z))
            continue;
          for (int ty = 0; ty < box.Layers; ty++)
            for (int tx = box.X; tx < box.X + box.Width; tx++)
              for (int tz = box.Z; tz < box.Z + box.Depth; tz++)
                if (Voxels[tx, ty, tz] == 0) {
                  Voxels[x, y, z] = 0;
                  Voxels[tx, ty, tz] = Metal;
                  return true;
                }
          return false;
        }
    return false;
  }

  private bool HasSlag() {
    foreach (byte voxel in Voxels)
      if (voxel == Slag)
        return true;
    return false;
  }

  private bool HasMetalOutsideForm() {
    Shingling.FormBox box = Box;
    for (int x = 0; x < 16; x++)
      for (int y = 0; y < 6; y++)
        for (int z = 0; z < 16; z++)
          if (Voxels[x, y, z] == Metal && !box.Contains(x, y, z))
            return true;
    return false;
  }

  private int SlagCount() {
    int count = 0;
    foreach (byte voxel in Voxels)
      if (voxel == Slag)
        count++;
    return count;
  }

  private int InFormCount() {
    Shingling.FormBox box = Box;
    int count = 0;
    for (int x = 0; x < 16; x++)
      for (int y = 0; y < 6; y++)
        for (int z = 0; z < 16; z++)
          if (Voxels[x, y, z] == Metal && box.Contains(x, y, z))
            count++;
    return count;
  }

  private int MetalCount() {
    int count = 0;
    foreach (byte voxel in Voxels)
      if (voxel == Metal)
        count++;
    return count;
  }
}
