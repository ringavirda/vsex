using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The filler cells of a machine whose mod was compiled against an exlib older than 0.9.0: they stand at the
/// machine's own turn, the load pass leaves them, and those the pass of 0.9.0 cleared are laid again.</summary>
public class OlderFillerHostTests {
  #region Compiled hosts

  private const string Old = "0.8.0.0";
  private const string Current = "0.9.0.0";

  /// <summary>Filler hosts compiled against a given exlib: each is the one type of an assembly written in memory.</summary>
  private static class CompiledAgainst {
    private const string ModName = "compiledmod";

    private static readonly ConcurrentDictionary<
      (Type Base, string Exlib, bool Published),
      Type
    > Types = [];

    /// <summary>A new block of a type derived from <paramref name="baseType"/> that adds <see cref="IFillerHost"/>, in an assembly that references exlib at <paramref name="exlib"/>, marked with <see cref="ExPublishedSaveKeysAttribute"/> when <paramref name="published"/>.</summary>
    public static Machine New(
      Type baseType,
      string exlib,
      bool published = false
    ) =>
      (Machine)
        Activator.CreateInstance(
          Types.GetOrAdd(
            (baseType, exlib, published),
            static key => Write(key.Base, key.Exlib, key.Published)
          )
        )!;

    private static Type Write(Type baseType, string exlib, bool published) {
      using var assembly = AssemblyDefinition.CreateAssembly(
        new AssemblyNameDefinition(ModName, new Version(1, 0, 0, 0)),
        ModName,
        ModuleKind.Dll
      );
      ModuleDefinition module = assembly.MainModule;
      var reference = new AssemblyNameReference("exlib", new Version(exlib));
      module.AssemblyReferences.Add(reference);
      if (published)
        assembly.CustomAttributes.Add(
          new CustomAttribute(
            module.ImportReference(
              typeof(ExPublishedSaveKeysAttribute).GetConstructor(
                Type.EmptyTypes
              )!
            )
          )
        );

      var type = new TypeDefinition(
        ModName,
        baseType.Name,
        Mono.Cecil.TypeAttributes.Public | Mono.Cecil.TypeAttributes.Class,
        module.ImportReference(baseType)
      );
      type.Interfaces.Add(
        new InterfaceImplementation(
          new TypeReference(
            typeof(IFillerHost).Namespace,
            nameof(IFillerHost),
            module,
            reference
          )
        )
      );
      module.Types.Add(type);
      var ctor = new MethodDefinition(
        ".ctor",
        Mono.Cecil.MethodAttributes.Public
          | Mono.Cecil.MethodAttributes.HideBySig
          | Mono.Cecil.MethodAttributes.SpecialName
          | Mono.Cecil.MethodAttributes.RTSpecialName,
        module.TypeSystem.Void
      );
      type.Methods.Add(ctor);
      ILProcessor il = ctor.Body.GetILProcessor();
      il.Emit(OpCodes.Ldarg_0);
      il.Emit(
        OpCodes.Call,
        module.ImportReference(baseType.GetConstructors()[0])
      );
      il.Emit(OpCodes.Ret);

      using var stream = new MemoryStream();
      assembly.Write(stream);
      return Assembly
        .Load(stream.ToArray())
        .GetType($"{ModName}.{baseType.Name}", throwOnError: true)!;
    }
  }

  /// <summary>A machine that lays its footprint at <see cref="LaysAt"/> and marks the pipe ports itself, as a boiler
  /// does. It is a filler host only once compiled.</summary>
  internal abstract class Machine : Block {
    public string Footprint = "";

    public virtual JsonObject? FillerOffsets => new(JToken.Parse(Footprint));

    protected int SideAngle => ExOrientation.AngleFromSide(Variant["side"]);

    protected abstract int LaysAt { get; }

    protected virtual List<FillerCell> LaidCells(BlockPos pos) =>
      StructureFillers.FootprintCells((IFillerHost)this, pos, LaysAt);

    public override void OnBlockPlaced(
      IWorldAccessor world,
      BlockPos blockPos,
      ItemStack? byItemStack = null
    ) {
      base.OnBlockPlaced(world, blockPos, byItemStack);
      StructureFillers.PlaceFillers(world, blockPos, LaidCells(blockPos));
      foreach (Vec3i marked in new Vec3i[] { new(0, 1, 0), new(0, 0, 2) }) {
        Vec3i turned = ExOrientation.RotateOffset(marked, LaysAt);
        if (
          world.BlockAccessor.GetBlockEntity(
            blockPos.AddCopy(turned.X, turned.Y, turned.Z)
          )
          is not BlockEntityStructureFiller be
        )
          continue;
        be.PortFace = "u";
        be.PortNetworkType = "pipe";
        be.MarkDirty(true);
      }
    }
  }

  internal class OwnStructureAngle : Machine {
    public int StructureAngle => (SideAngle + 180) % 360;
    protected override int LaysAt => StructureAngle;
  }

  // Below zero on the north side.
  internal class OwnBodyAngle : Machine {
    protected int BodyAngle => SideAngle - 180;
    protected override int LaysAt => (SideAngle + 180) % 360;
  }

  internal class NoTurn : Machine {
    protected override int LaysAt => SideAngle;
  }

  internal class BothTurns : OwnStructureAngle {
    protected int BodyAngle => SideAngle + 90;
  }

  internal class TurnOfAnotherType : OwnBodyAngle {
    public float StructureAngle => 45f;
  }

  internal class TurnOfTheSide : Machine {
    public int StructureAngle => SideAngle;
    protected override int LaysAt => SideAngle;
  }

  internal class FailsToTurn : Machine {
    public int StructureAngle =>
      throw new InvalidOperationException("no turn here");
    protected override int LaysAt => 0;
  }

  // A virtual member of the interface's name and type is its implementation.
  internal class Implements : Machine {
    public virtual int StructureAngle => (SideAngle + 180) % 360;
    protected override int LaysAt => StructureAngle;
  }

  internal class LaysOneMore : OwnStructureAngle {
    protected override List<FillerCell> LaidCells(BlockPos pos) =>
      [.. base.LaidCells(pos), new FillerCell(pos.UpCopy(2), false, null)];
  }

  internal class LaysOneLess : OwnStructureAngle {
    protected override List<FillerCell> LaidCells(BlockPos pos) =>
      [.. base.LaidCells(pos).Skip(1)];
  }

  internal class ClearsOneItLaid : LaysOneMore {
    public int IdRead;

    public override void OnBlockPlaced(
      IWorldAccessor world,
      BlockPos blockPos,
      ItemStack? byItemStack = null
    ) {
      base.OnBlockPlaced(world, blockPos, byItemStack);
      IBlockAccessor ba = world.BlockAccessor;
      BlockPos top = blockPos.UpCopy(2);
      IdRead = ba.GetBlockId(top);
      if (ba.GetBlock(top).Id != 0)
        ba.SetBlock(0, top);
    }
  }

  internal class WritesItsEntity : OwnStructureAngle {
    public override void OnBlockPlaced(
      IWorldAccessor world,
      BlockPos blockPos,
      ItemStack? byItemStack = null
    ) {
      base.OnBlockPlaced(world, blockPos, byItemStack);
      IBlockAccessor ba = world.BlockAccessor;
      if (ba.GetBlockEntity(blockPos) is PlacedCounter plain)
        plain.Placed++;
      if (ba.GetBlockEntity<PlacedCounter>(blockPos) is { } typed)
        typed.Placed++;
    }
  }

  internal class PlacedCounter : BlockEntity {
    public int Placed;
  }

  internal class ScattersAtPlacing : OwnStructureAngle {
    public override void OnBlockPlaced(
      IWorldAccessor world,
      BlockPos blockPos,
      ItemStack? byItemStack = null
    ) {
      base.OnBlockPlaced(world, blockPos, byItemStack);
      world.BlockAccessor.ExchangeBlock(0, blockPos.UpCopy(2));
      world.SpawnItemEntity(new ItemStack(this), blockPos.ToVec3d());
    }
  }

  internal class FailsToPlace : OwnStructureAngle {
    public bool Fails;

    protected override List<FillerCell> LaidCells(BlockPos pos) =>
      Fails
        ? throw new InvalidOperationException("no room here")
        : base.LaidCells(pos);
  }

  #endregion

  #region Fixtures

  private const string Hosted = "test.Hosted";

  private static readonly Vec3i Declared = new(0, 0, 1);
  private static readonly Vec3i Opposite = new(0, 0, -1);
  private static readonly Vec3i Above = new(0, 1, 0);
  private static readonly Vec3i Far = new(0, 0, 2);
  private static readonly Vec3i Beside = new(1, 0, 0);

  // Declared, Opposite and Above stand at either turn; 0.9.0 clears Far and Beside.
  private const string Rows = """
    [
      { "x": 0, "y": 0, "z": 1, "portFace": "east", "portNetwork": "axle", "attachFaces": "e" },
      { "x": 0, "y": 0, "z": -1, "allowAttach": true },
      { "x": 0, "y": 1, "z": 0 },
      { "x": 0, "y": 0, "z": 2, "behaviors": [ { "code": "test.Hosted", "face": "north", "properties": { "n": 3 } } ] },
      { "x": 1, "y": 0, "z": 0, "allowAttach": true, "attachFaces": "e",
        "collisionBox": { "x1": 0, "y1": 0, "z1": 0, "x2": 0.5, "y2": 0.5, "z2": 1 } }
    ]
    """;

  // No cell stands at both turns, as on the mechanical pump.
  private const string OneSided =
    """[ { "x": 0, "y": 0, "z": 1 }, { "x": 0, "y": 0, "z": 2 } ]""";

  private sealed class HostedBehavior(BlockEntity be, bool fails)
    : BlockEntityBehavior(be) {
    public override void Initialize(ICoreAPI api, JsonObject properties) {
      base.Initialize(api, properties);
      if (fails)
        throw new InvalidOperationException("no start here");
    }
  }

  private sealed class Rig : IDisposable {
    // Its west neighbour cell is in another chunk column.
    public readonly BlockPos At = new(3 * GlobalConstants.ChunkSize, 5, 112);
    public readonly TestWorld World = new();
    public readonly Machine Block;
    public bool HostedFails;
    private readonly Machine _asCurrent;
    private readonly int _turn;

    /// <param name="turn">The turn the machine lays its footprint at, in degrees.</param>
    public Rig(
      Type host,
      string side = "north",
      int turn = 180,
      string rows = Rows,
      string exlib = Old
    ) {
      _turn = turn;
      World.RegisterBlockEntityFactory(
        "test.Filler",
        () => new BlockEntityStructureFiller()
      );
      World.RegisterBlockEntityBehaviorFactory(
        Hosted,
        be => new HostedBehavior(be, HostedFails)
      );
      World.Filler.EntityClass = "test.Filler";
      World.Register(World.Filler);
      _asCurrent = Made(host, Current, side, rows, 701);
      World.Register(_asCurrent);
      Block = Made(host, exlib, side, rows, 700);
      World.Place(At, Block);
      Block.OnBlockPlaced(World.World, At, null);
    }

    public static Machine Made(
      Type host,
      string exlib,
      string side,
      string rows,
      int id
    ) {
      Machine block = TestBlocks.Configure(
        CompiledAgainst.New(host, exlib),
        $"test:machine-{exlib[2]}-{side}",
        id,
        ("side", side)
      );
      block.Footprint = rows;
      return block;
    }

    public BlockPos Cell(Vec3i offset) {
      Vec3i turned = ExOrientation.RotateOffset(offset, _turn);
      return At.AddCopy(turned.X, turned.Y, turned.Z);
    }

    public BlockEntityStructureFiller Filler(Vec3i offset) =>
      Assert.IsType<BlockEntityStructureFiller>(
        World.Accessor.GetBlockEntity(Cell(offset))
      );

    public bool IsAir(Vec3i offset) =>
      World.Accessor.GetBlock(Cell(offset)).Id == 0;

    /// <summary>One opening of the world: a new pass over <paramref name="first"/>, then every cell round the
    /// machine.</summary>
    public void Open(params BlockPos[] first) {
      var pass = new FootprintAtLoad();
      ReflectionHelpers.SetField(pass, "_sapi", World.Api);
      ReflectionHelpers.Invoke(pass, "EnsureInitialized");
      foreach (BlockPos at in first.Concat(Around()))
        ReflectionHelpers.Invoke(pass, "VisitCell", World.Accessor, at, 0);
      pass.Run();
    }

    /// <summary>Puts the machine of <see cref="Implements"/>, compiled against 0.9.0, in the place of this one.</summary>
    public void Rebuild(string rows, bool published) {
      Machine rebuilt = TestBlocks.Configure(
        CompiledAgainst.New(typeof(Implements), Current, published),
        $"test:rebuilt-{Block.Variant["side"]}",
        702,
        ("side", Block.Variant["side"])
      );
      rebuilt.Footprint = rows;
      World.Register(rebuilt);
      World.Place(At, rebuilt);
    }

    // Opens the world with the same machine compiled against 0.9.0, whose pass knew no older host.
    public void OpenOnCurrent() {
      World.Place(At, _asCurrent);
      Open();
      World.Place(At, Block);
    }

    public void Clear(Vec3i offset) => World.Accessor.SetBlock(0, Cell(offset));

    /// <summary>What stands in each cell round the machine, a filler as it saves itself.</summary>
    public string[] Cells() => [.. Around().Select(Describe)];

    private string Describe(BlockPos at) {
      if (
        World.Accessor.GetBlockEntity(at) is not BlockEntityStructureFiller be
      )
        return $"{at} {World.Accessor.GetBlock(at).Code}";
      var tree = new TreeAttribute();
      be.ToTreeAttributes(tree);
      return $"{at} {tree.ToJsonToken()} relative {be.LinkIsRelative}";
    }

    private IEnumerable<BlockPos> Around() =>
      from x in Enumerable.Range(-3, 7)
      from y in Enumerable.Range(0, 3)
      from z in Enumerable.Range(-3, 7)
      select At.AddCopy(x, y, z);

    public string[] Lines(string part) =>
      [
        .. World
          .Log.Entries.Select(e => e.Message)
          .Where(m => m.Contains(part)),
      ];

    public void AssertNothingWritten() {
      World
        .Accessor.DidNotReceive()
        .SetBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
      World.Accessor.DidNotReceive().MarkBlockEntityDirty(Arg.Any<BlockPos>());
    }

    public void Dispose() => World.Dispose();
  }

  private const string LaidAgain = "are laid again";
  private const string NotCertain = "is not certain; left as it is";

  /// <summary>Each host kind on each side, with the turn it lays its footprint at.</summary>
  public static TheoryData<Type, string, int> Hosts() {
    var data = new TheoryData<Type, string, int>();
    foreach (
      (string side, int turn) in new[]
      {
        ("north", 0),
        ("west", 90),
        ("south", 180),
        ("east", 270),
      }
    ) {
      data.Add(typeof(OwnStructureAngle), side, (turn + 180) % 360);
      data.Add(typeof(OwnBodyAngle), side, (turn + 180) % 360);
      data.Add(typeof(NoTurn), side, turn);
    }
    return data;
  }

  /// <summary>The hosts of <see cref="Hosts"/> with a turn of their own.</summary>
  public static TheoryData<Type, string, int> TurnedHosts() {
    var data = new TheoryData<Type, string, int>();
    foreach (object[] row in Hosts())
      if ((Type)row[0] != typeof(NoTurn))
        data.Add((Type)row[0], (string)row[1], (int)row[2]);
    return data;
  }

  #endregion

  #region The turn

  [Theory]
  [MemberData(nameof(Hosts))]
  public void An_older_host_answers_the_turn_it_lays_at(
    Type host,
    string side,
    int turn
  ) {
    using var rig = new Rig(host, side, turn);

    Assert.Equal(turn, ((IFillerHost)rig.Block).StructureAngle);
  }

  [Theory]
  [InlineData(typeof(BothTurns))]
  [InlineData(typeof(TurnOfAnotherType))]
  [InlineData(typeof(Implements))]
  public void The_turn_is_a_whole_StructureAngle_before_a_BodyAngle(Type host) {
    using var rig = new Rig(host, "east", 90);

    Assert.Equal(90, ((IFillerHost)rig.Block).StructureAngle);
  }

  [Theory]
  [InlineData(typeof(OwnStructureAngle), "north", 0)]
  [InlineData(typeof(OwnStructureAngle), "west", 90)]
  [InlineData(typeof(OwnBodyAngle), "south", 180)]
  [InlineData(typeof(OwnBodyAngle), "east", 270)]
  public void A_host_of_0_9_answers_the_turn_of_its_side(
    Type host,
    string side,
    int turn
  ) {
    using var rig = new Rig(host, side, (turn + 180) % 360, exlib: Current);

    Assert.Equal(turn, ((IFillerHost)rig.Block).StructureAngle);
  }

  #endregion

  #region The load pass

  [Theory]
  [MemberData(nameof(Hosts))]
  public void The_pass_leaves_the_cells_and_ports_of_an_older_machine(
    Type host,
    string side,
    int turn
  ) {
    using var rig = new Rig(host, side, turn);
    string[] placed = rig.Cells();
    Assert.Equal("u", rig.Filler(Above).PortFace);
    Assert.Equal("u", rig.Filler(Far).PortFace);
    rig.World.Accessor.ClearReceivedCalls();

    rig.Open();

    Assert.Equal(placed, rig.Cells());
    rig.AssertNothingWritten();
    Assert.Empty(rig.Lines("[exlib]"));
  }

  [Fact]
  public void A_cell_an_older_machine_lays_beyond_its_footprint_is_left() {
    using var rig = new Rig(typeof(LaysOneMore));
    string[] placed = rig.Cells();
    Assert.False(rig.IsAir(new Vec3i(0, 2, 0)));

    rig.Open();

    Assert.Equal(placed, rig.Cells());
  }

  [Theory]
  [MemberData(nameof(TurnedHosts))]
  public void The_pass_brings_a_machine_of_0_9_to_the_turn_of_its_side(
    Type host,
    string side,
    int turn
  ) {
    using var rig = new Rig(host, side, turn, exlib: Current);
    string declared = rig.Filler(Declared).PortFace!;

    rig.Open();

    Assert.True(rig.IsAir(Far));
    Assert.True(rig.IsAir(Beside));
    Assert.Null(rig.Filler(Above).PortFace);
    Assert.Null(rig.Filler(Declared).PortFace);
    Assert.Equal(
      ExOrientation.RotateSideWord(declared, 180),
      rig.Filler(Opposite).PortFace
    );
    Assert.Empty(rig.Lines(LaidAgain));
  }

  #endregion

  #region Healing

  [Theory]
  [MemberData(nameof(TurnedHosts))]
  public void Cleared_cells_are_laid_again_with_their_ports_and_links(
    Type host,
    string side,
    int turn
  ) {
    using var rig = new Rig(host, side, turn);
    string[] placed = rig.Cells();
    rig.OpenOnCurrent();
    Assert.True(rig.IsAir(Far));
    Assert.True(rig.IsAir(Beside));
    Assert.Null(rig.Filler(Above).PortFace);

    rig.Open();

    Assert.Equal(placed, rig.Cells());
    Assert.Equal(rig.At, rig.Filler(Far).Principal);
    Assert.Single(rig.Filler(Far).Behaviors.OfType<HostedBehavior>());
    Assert.Contains("2 of its 5", Assert.Single(rig.Lines(LaidAgain)));
  }

  [Theory]
  [InlineData("north", 180, Rows)]
  [InlineData("east", 90, Rows)]
  [InlineData("north", 180, OneSided)]
  public void A_machine_whose_mod_was_built_again_since_gets_its_cells_back(
    string side,
    int turn,
    string rows
  ) {
    using var whole = new Rig(typeof(OwnStructureAngle), side, turn, rows);
    whole.Rebuild(rows, published: true);
    whole.Open();
    using var rig = new Rig(typeof(OwnStructureAngle), side, turn, rows);
    rig.OpenOnCurrent();
    Assert.True(rig.IsAir(Far));
    rig.Rebuild(rows, published: true);

    rig.Open();

    Assert.Equal(whole.Cells(), rig.Cells());
    Assert.Equal(rig.At, rig.Filler(Far).Principal);
    Assert.Empty(whole.Lines(LaidAgain));
    Assert.Single(rig.Lines(LaidAgain));
  }

  [Fact]
  public void A_machine_of_a_mod_with_no_older_saves_is_left_without_its_cells() {
    using var rig = new Rig(typeof(OwnStructureAngle));
    rig.OpenOnCurrent();
    rig.Rebuild(Rows, published: false);

    rig.Open();

    Assert.True(rig.IsAir(Far));
    Assert.Equal(
      2,
      rig.Lines("is gone; left as it is").Count(l => l.Contains("rebuilt"))
    );
  }

  [Fact]
  public void Healing_twice_changes_nothing() {
    using var rig = new Rig(typeof(OwnStructureAngle));
    rig.OpenOnCurrent();
    rig.Open();
    string[] healed = rig.Cells();
    rig.World.Accessor.ClearReceivedCalls();

    rig.Open();

    Assert.Equal(healed, rig.Cells());
    rig.AssertNothingWritten();
    Assert.Single(rig.Lines("[exlib]"), l => l.Contains(LaidAgain));
  }

  [Fact]
  public void A_machine_that_lost_every_cell_to_0_9_is_healed() {
    using var rig = new Rig(typeof(OwnStructureAngle), rows: OneSided);
    string[] placed = rig.Cells();
    rig.OpenOnCurrent();
    Assert.True(rig.IsAir(Declared));
    Assert.True(rig.IsAir(Far));

    rig.Open();

    Assert.Equal(placed, rig.Cells());
  }

  [Fact]
  public void A_machine_that_clears_a_cell_it_laid_is_healed() {
    using var rig = new Rig(typeof(ClearsOneItLaid));
    string[] placed = rig.Cells();
    Assert.True(rig.IsAir(new Vec3i(0, 2, 0)));
    rig.OpenOnCurrent();

    rig.Open();

    Assert.Equal(placed, rig.Cells());
    Assert.Equal(
      rig.World.Filler.Id,
      Assert.IsAssignableFrom<ClearsOneItLaid>(rig.Block).IdRead
    );
    Assert.Single(rig.Lines(LaidAgain));
  }

  [Fact]
  public void A_filler_whose_link_was_lost_is_linked_again() {
    using var rig = new Rig(typeof(OwnStructureAngle));
    string[] placed = rig.Cells();
    rig.OpenOnCurrent();
    foreach (Vec3i offset in new[] { Declared, Opposite, Above }) {
      rig.Filler(offset).Principal = null;
      rig.Filler(offset).LinkIsRelative = false;
    }

    rig.Open();

    Assert.Equal(placed, rig.Cells());
  }

  [Fact]
  public void A_cell_built_in_is_left_and_the_others_are_laid() {
    using var rig = new Rig(typeof(OwnStructureAngle));
    BlockEntityStructureFiller beside = rig.Filler(Beside);
    rig.OpenOnCurrent();
    var stone = TestBlocks.Configure(new Block(), "test:stone", 690);
    rig.World.Place(rig.Cell(Far), stone);

    rig.Open();

    Assert.Same(stone, rig.World.Accessor.GetBlock(rig.Cell(Far)));
    Assert.Equal(beside.AttachFaces, rig.Filler(Beside).AttachFaces);
    Assert.Equal(rig.At, rig.Filler(Beside).Principal);
    Assert.Equal("u", rig.Filler(Above).PortFace);
    Assert.Contains("1 of its 5", Assert.Single(rig.Lines(LaidAgain)));
  }

  [Fact]
  public void Grass_gives_way_to_a_cell_unless_it_has_an_entity() {
    using var rig = new Rig(typeof(OwnStructureAngle));
    rig.OpenOnCurrent();
    var grass = TestBlocks.Configure(new Block(), "test:grass", 690);
    grass.Replaceable = 9000;
    var entity = new BlockEntityStructureFiller();
    rig.World.Place(rig.Cell(Far), grass);
    rig.World.Place(rig.Cell(Beside), grass, entity);

    rig.Open();

    Assert.Equal(rig.At, rig.Filler(Far).Principal);
    Assert.Same(grass, rig.World.Accessor.GetBlock(rig.Cell(Beside)));
    Assert.Same(entity, rig.Filler(Beside));
  }

  [Fact]
  public void A_filler_of_a_neighbour_is_left() {
    using var rig = new Rig(typeof(OwnStructureAngle));
    rig.OpenOnCurrent();
    BlockPos neighbour = rig.Cell(Far).AddCopy(0, 0, -1);
    rig.World.Place(
      neighbour,
      TestBlocks.Configure(new Block(), "test:neighbour", 690)
    );
    rig.World.PlaceFiller(rig.Cell(Far), null, neighbour);

    rig.Open();

    Assert.Equal(neighbour, rig.Filler(Far).Principal);
    Assert.Null(rig.Filler(Far).PortFace);
    Assert.False(rig.IsAir(Beside));
  }

  [Theory]
  [InlineData(typeof(LaysOneMore))]
  [InlineData(typeof(LaysOneLess))]
  [InlineData(typeof(FailsToPlace))]
  public void A_machine_that_lays_other_cells_than_its_footprint_is_left(
    Type host
  ) {
    using var rig = new Rig(host);
    rig.OpenOnCurrent();
    if (rig.Block is FailsToPlace failing) {
      failing.Fails = true;
      rig.World.Log.Expect(EnumLogType.Warning, "no room here");
    }
    string[] harmed = rig.Cells();
    rig.World.Accessor.ClearReceivedCalls();

    rig.Open();

    Assert.Equal(harmed, rig.Cells());
    rig.AssertNothingWritten();
    Assert.Single(rig.Lines(NotCertain));
    Assert.All(
      rig.Lines("no room here"),
      l => Assert.Contains(nameof(InvalidOperationException), l)
    );
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_filler_at_the_turn_of_the_side_stops_healing_only_when_linked(
    bool linked
  ) {
    using var rig = new Rig(typeof(OwnStructureAngle));
    rig.OpenOnCurrent();
    // Where Far stands at the turn of the side.
    BlockPos stray = rig.At.AddCopy(0, 0, 2);
    rig.World.PlaceFiller(stray, null, rig.At);
    if (!linked)
      (
        (BlockEntityStructureFiller)rig.World.Accessor.GetBlockEntity(stray)
      ).Principal = null;

    rig.Open();

    Assert.Equal(linked, rig.IsAir(Far));
    Assert.Equal(linked ? 1 : 0, rig.Lines(NotCertain).Length);
  }

  [Fact]
  public void A_machine_that_throws_does_not_stop_the_pass() {
    using var rig = new Rig(typeof(OwnStructureAngle));
    string[] placed = rig.Cells();
    rig.OpenOnCurrent();
    BlockPos throwing = rig.At.AddCopy(9, 0, 0);
    rig.World.Place(
      throwing,
      Rig.Made(typeof(FailsToTurn), Old, "south", Rows, 702)
    );
    rig.World.Log.Expect(EnumLogType.Warning, "no turn here");

    rig.Open(throwing);

    Assert.Equal(placed, rig.Cells());
    string line = Assert.Single(rig.Lines("no turn here"));
    Assert.Contains($"test:machine-8-south at {throwing}", line);
    Assert.Contains(nameof(InvalidOperationException), line);
  }

  [Fact]
  public void LiveEntity_of_the_machine_is_not_written_by_healing() {
    using var rig = new Rig(typeof(WritesItsEntity));
    string[] placed = rig.Cells();
    rig.OpenOnCurrent();
    var live = new PlacedCounter();
    rig.World.Place(rig.At, rig.Block, live);

    rig.Open();

    Assert.Equal(0, live.Placed);
    Assert.Equal(placed, rig.Cells());
  }

  [Fact]
  public void Healing_cut_short_is_finished_at_the_next_load() {
    using var rig = new Rig(typeof(OwnStructureAngle));
    string[] placed = rig.Cells();
    rig.OpenOnCurrent();
    rig.HostedFails = true;
    rig.World.Log.Expect(EnumLogType.Warning, "no start here");

    rig.Open();

    Assert.Equal("u", rig.Filler(Above).PortFace);
    Assert.True(rig.IsAir(Beside));
    rig.HostedFails = false;
    rig.Open();
    Assert.Equal(placed, rig.Cells());
  }

  [Fact]
  public void What_placing_does_beside_its_cells_is_not_done_by_healing() {
    using var rig = new Rig(typeof(ScattersAtPlacing));
    rig.OpenOnCurrent();
    var stone = TestBlocks.Configure(new Block(), "test:stone", 690);
    BlockPos top = rig.At.UpCopy(2);
    rig.World.Place(top, stone);
    Assert.Single(rig.World.Spawns);

    rig.Open();

    Assert.Single(rig.Lines(LaidAgain));
    Assert.Same(stone, rig.World.Accessor.GetBlock(top));
    Assert.Single(rig.World.Spawns);
  }

  [Fact]
  public void A_machine_with_no_filler_where_0_9_left_some_is_left() {
    using var rig = new Rig(typeof(OwnStructureAngle));
    foreach (Vec3i at in new[] { Declared, Opposite, Above, Far, Beside })
      rig.Clear(at);
    string[] bare = rig.Cells();

    rig.Open();

    Assert.Equal(bare, rig.Cells());
    Assert.Empty(rig.Lines("[exlib]"));
  }

  [Theory]
  [InlineData(typeof(NoTurn), 0)]
  [InlineData(typeof(TurnOfTheSide), 0)]
  [InlineData(typeof(Implements), 180)]
  public void A_hole_0_9_did_not_make_is_left(Type host, int turn) {
    using var rig = new Rig(host, turn: turn);
    rig.Clear(Far);
    string[] holed = rig.Cells();

    rig.Open();

    Assert.Equal(holed, rig.Cells());
    Assert.Empty(rig.Lines("[exlib]"));
  }

  [Fact]
  public void A_machine_across_an_unloaded_column_is_healed_when_it_loads() {
    using var rig = new Rig(typeof(OwnStructureAngle));
    string[] placed = rig.Cells();
    rig.OpenOnCurrent();
    string[] harmed = rig.Cells();
    ICoreServerAPI api = rig.World.Api;
    Action<float>? tick = null;
    api.Event.When(e =>
        e.RegisterGameTickListener(
          Arg.Any<Action<float>>(),
          Arg.Any<int>(),
          Arg.Any<int>()
        )
      )
      .Do(c => tick = c.Arg<Action<float>>());
    var pass = new FootprintAtLoad();
    pass.StartServerSide(api);
    ReflectionHelpers.Invoke(pass, "EnsureInitialized");
    BlockPos away = rig.Cell(Beside);
    rig.World.UnloadChunkAt(away);
    ReflectionHelpers.Invoke(
      pass,
      "VisitCell",
      rig.World.Accessor,
      rig.At,
      rig.Block.BlockId
    );
    tick!(0.2f);
    rig.World.LoadChunkAt(away);
    Assert.Equal(harmed, rig.Cells());

    api.Event.ChunkColumnLoaded += Raise.Event<ChunkColumnLoadedDelegate>(
      new Vec2i(2, 3),
      Array.Empty<IWorldChunk>()
    );
    tick(0.2f);

    Assert.Equal(placed, rig.Cells());
    Assert.Single(rig.Lines(LaidAgain));
  }

  #endregion
}
