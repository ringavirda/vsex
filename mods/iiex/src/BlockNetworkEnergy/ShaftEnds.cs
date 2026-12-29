using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy;

/// <summary>What one end of a main shaft cell draws of its lap joint.</summary>
internal enum EndState : byte {
  /// <summary>The lap cut with no key.</summary>
  Free,

  /// <summary>The lap cut and its key.</summary>
  Keyed,
}

/// <summary>What stands against the end of a main shaft cell.</summary>
internal enum EndKind {
  /// <summary>A shaft cell on the same axis.</summary>
  Joined,

  /// <summary>A machine port the cell shares a crossing with.</summary>
  Port,

  /// <summary>Air, or any block that crosses nothing.</summary>
  Free,

  /// <summary>A wall box, its shaft face or its brick.</summary>
  Box,

  /// <summary>A chunk that is not loaded.</summary>
  Unknown,
}

/// <summary>Chooses which groups of <c>shaft.json</c>, carried too by the wall box shapes, a main shaft cell or wall box
/// draws at its two ends, N the shape's z16 end and S its z0 end: one lip half by <see cref="Lip"/>, the Joint seams and
/// the key. An end against a flush port (<see cref="BEBehaviorFlushPortMember"/>) draws them out of Flush{N|S}, 3 voxels
/// further in, with the barrel 6 short of that face. Both ends are held as one byte, the N state plus three times the S
/// state, plus <see cref="FlushNBit"/> and <see cref="FlushSBit"/>.</summary>
internal static class ShaftEnds {
  private const string Barrel = "Shaft1";

  /// <summary>The ends byte's bit for an N end against a flush port.</summary>
  internal const byte FlushNBit = 64;

  /// <summary>The ends byte's bit for an S end against a flush port.</summary>
  internal const byte FlushSBit = 128;

  private const byte StateMask = 63;

  private static readonly string[] BarrelPieces =
  [
    "Core",
    "Shaft2",
    "Chamfer1",
    "Chamfer2",
    "Chamfer3",
    "Chamfer4",
  ];
  private const string NetworkType = "mpshaft";

  private static readonly ConcurrentDictionary<string, string[]> PathCache =
    new();

  /// <summary>The world face the N end of a cell of <paramref name="block"/> lies on: the shape's +z turned by its
  /// rotateX, rotateY and rotateZ in the order the turning renderer composes them. A wall box takes its axis's face, its
  /// ud shape turning the shaft itself.</summary>
  /// <param name="block">The shaft block, with its shape rotation.</param>
  /// <returns>The face the N end looks onto.</returns>
  internal static BlockFacing NorthFace(Block block) =>
    block is BlockShaftWallBox box
      ? NorthFace(box.Axis)
      : NorthFace(
        block.Shape.rotateX,
        block.Shape.rotateY,
        block.Shape.rotateZ
      );

  /// <summary>The world face the N end of a main shaft cell on <paramref name="axis"/> lies on, with the shaft's
  /// rotations: none on z, rotateY 90 on x, rotateX 90 on y.</summary>
  internal static BlockFacing NorthFace(EnumAxis axis) =>
    axis switch {
      EnumAxis.X => NorthFace(0f, 90f, 0f),
      EnumAxis.Y => NorthFace(90f, 0f, 0f),
      _ => NorthFace(0f, 0f, 0f),
    };

  /// <summary>The world direction the shape's +y takes in a main shaft cell on <paramref name="axis"/>: the side its
  /// LipS halves lie on.</summary>
  internal static Vec3f Up(EnumAxis axis) {
    float[] m = Rotation(
      axis == EnumAxis.Y ? 90f : 0f,
      axis == EnumAxis.X ? 90f : 0f,
      0f
    );
    return new Vec3f(m[4], m[5], m[6]);
  }

  /// <summary>The lip half an end looking onto <paramref name="outward"/> shows: <c>LipN</c> when the face is the
  /// <see cref="NorthFace(EnumAxis)"/> of its axis, <c>LipS</c> otherwise. The two ends of any joint on one axis
  /// look onto opposite faces, so they show the two halves.</summary>
  internal static string Lip(BlockFacing outward) =>
    outward == NorthFace(outward.Axis) ? "LipN" : "LipS";

  /// <summary>The lip half that is not <paramref name="lip"/>.</summary>
  internal static string Other(string lip) => lip == "LipN" ? "LipS" : "LipN";

  /// <summary>The group of the lip half a port leaves undrawn.</summary>
  /// <param name="port">The name both halves' groups begin with, such as <c>CouplingN</c>.</param>
  /// <param name="showsLipN">Which half the port shows; null hides none.</param>
  internal static string[] HiddenHalf(string port, bool? showsLipN) =>
    showsLipN is { } lipN ? [port + (lipN ? "LipS" : "LipN")] : [];

  private static BlockFacing NorthFace(
    float rotateX,
    float rotateY,
    float rotateZ
  ) {
    float[] m = Rotation(rotateX, rotateY, rotateZ);
    return BlockFacing.FromVector(m[8], m[9], m[10]);
  }

  // Degrees, composed X then Y then Z as the turning renderer does.
  private static float[] Rotation(float rotateX, float rotateY, float rotateZ) {
    float[] m = Mat4f.Create();
    Mat4f.RotateX(m, m, rotateX * GameMath.DEG2RAD);
    Mat4f.RotateY(m, m, rotateY * GameMath.DEG2RAD);
    Mat4f.RotateZ(m, m, rotateZ * GameMath.DEG2RAD);
    return m;
  }

  /// <summary>What stands against the cell at <paramref name="pos"/> on <paramref name="face"/>: a wall box is a box, a
  /// shaft cell on the same axis is joined, a bevel junction connecting back or a member with a crossing back onto the
  /// cell is a port, anything else is free. A coupling and a flywheel's axle end are
  /// ports.</summary>
  /// <param name="world">The accessor the cells are read through.</param>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="face">The face of the cell the end lies on.</param>
  /// <returns>The kind; <see cref="EndKind.Unknown"/> when the neighbour's chunk is not loaded.</returns>
  internal static EndKind Kind(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) {
    BlockPos beside = pos.AddCopy(face);
    if (world.GetChunkAtBlockPos(beside) == null)
      return EndKind.Unknown;
    Block neighbour = world.GetBlock(beside);
    if (neighbour is BlockShaftWallBox)
      return EndKind.Box;
    if (neighbour is BlockCastIronBevel bevel)
      return bevel.HasConnectorAt(world, beside, face.Opposite)
        ? EndKind.Port
        : EndKind.Free;
    if (
      neighbour is BlockCastIronShaft shaft
      && shaft.HasConnectorAt(face.Opposite)
    )
      return EndKind.Joined;
    if (NetworkMembership.Resolve(world, beside, NetworkType) is { } member) {
      var back = new NodeCrossing(face.Opposite);
      foreach (byte slot in member.Slots(world, beside))
        if (member.Crossings(world, new NodeKey(beside, slot)).Contains(back))
          return EndKind.Port;
    }
    return EndKind.Free;
  }

  /// <summary>Whether the port beside the cell at <paramref name="pos"/> on <paramref name="face"/> draws its lip
  /// wholly outside its face: a flush port membership there.</summary>
  internal static bool FlushPort(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) =>
    NetworkMembership.Resolve(world, pos.AddCopy(face), NetworkType)
      is BEBehaviorFlushPortMember { FlushPort: true };

  /// <summary>The state of both ends of the cell at <paramref name="pos"/>. A key shows once the joint's shaft key is
  /// fitted, on the N end of a joined pair and on either end against a port. An end against a flush port sets its
  /// flush bit.</summary>
  /// <param name="world">The accessor the cells are read through.</param>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="block">The cell's block.</param>
  /// <param name="current">The cell's present ends; an end whose neighbour is not loaded keeps its state.</param>
  /// <returns>The ends byte.</returns>
  internal static byte Compute(
    IBlockAccessor world,
    BlockPos pos,
    Block block,
    byte current
  ) {
    BlockFacing north = NorthFace(block);
    (EndState n, bool flushN) = End(world, pos, north, true, current);
    (EndState s, bool flushS) = End(world, pos, north.Opposite, false, current);
    return (byte)(
      (int)n + 3 * (int)s + (flushN ? FlushNBit : 0) + (flushS ? FlushSBit : 0)
    );
  }

  /// <summary>One end's state out of an ends byte.</summary>
  internal static EndState Of(byte ends, bool north) =>
    (EndState)(north ? (ends & StateMask) % 3 : (ends & StateMask) / 3);

  /// <summary>Whether one end of an ends byte stands against a flush port.</summary>
  internal static bool Flush(byte ends, bool north) =>
    (ends & (north ? FlushNBit : FlushSBit)) != 0;

  private static (EndState State, bool Flush) End(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face,
    bool north,
    byte current
  ) =>
    Kind(world, pos, face) switch {
      EndKind.Unknown => (Of(current, north), Flush(current, north)),
      EndKind.Free => (EndState.Free, false),
      EndKind.Box when !OnShaft(world, pos, face) => (EndState.Free, false),
      EndKind.Joined or EndKind.Box when !north => (EndState.Free, false),
      EndKind.Joined or EndKind.Box => (Keyed(world, pos, face), false),
      _ => (Keyed(world, pos, face), FlushPort(world, pos, face)),
    };

  private static bool OnShaft(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) =>
    world.GetBlock(pos.AddCopy(face)) is BlockShaftWallBox box
    && box.HasConnectorAt(face.Opposite);

  private static EndState Keyed(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) => Fitted(world, pos, face) ? EndState.Keyed : EndState.Free;

  /// <summary>Whether the joint on <paramref name="face"/> holds a fitted key: either piece of the joint records it.</summary>
  private static bool Fitted(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) {
    BEBehaviorAssembled? own = world
      .GetBlockEntity(pos)
      ?.GetBehavior<BEBehaviorAssembled>();
    BEBehaviorAssembled? other = world
      .GetBlockEntity(pos.AddCopy(face))
      ?.GetBehavior<BEBehaviorAssembled>();
    return Holds(own, face) || Holds(other, face.Opposite);
  }

  private static bool Holds(BEBehaviorAssembled? record, BlockFacing arm) =>
    record != null && (record.FastenerAt(arm) != null || record.FreeAt(arm));

  /// <summary>The element paths a cell of <paramref name="block"/> draws with <paramref name="ends"/>: the shape's other
  /// roots, the barrel and its chamfers, and the lip, seam and key groups the ends and the block's turn choose. With a
  /// flush end the barrel is the Barrel{N|S|NS} group for the flush ends, and a JointN or JointS drawn at that end is
  /// left out.</summary>
  /// <param name="api">The API the shape is read through.</param>
  /// <param name="block">The shaft block.</param>
  /// <param name="ends">The ends byte.</param>
  /// <returns>The paths; the whole shape when it cannot be read.</returns>
  internal static string[] Paths(ICoreAPI api, Block block, byte ends) {
    BlockFacing north = NorthFace(block);
    string lipN = Lip(north);
    string lipS = Lip(north.Opposite);
    string key = $"{block.Shape.Base}|{ends}|{lipN}{lipS}";
    if (PathCache.TryGetValue(key, out string[]? known))
      return known;
    if (
      ExMeshCache.LoadShape(api, ExMeshCache.ShapePathOf(block))
      is not { } shape
    )
      return ["*"];
    string[] endGroups =
    [
      "EndNLipN",
      "EndNLipS",
      "EndNJoint",
      "EndSLipN",
      "EndSLipS",
      "EndSJoint",
      "KeyN",
      "KeyS",
      "BarrelN",
      "BarrelS",
      "BarrelNS",
      "FlushN",
      "FlushS",
    ];
    bool flushN = Flush(ends, true);
    bool flushS = Flush(ends, false);
    string flushed = (flushN ? "N" : "") + (flushS ? "S" : "");
    var paths = new List<string>();
    foreach (ShapeElement root in shape.Elements)
      if (root.Name != Barrel)
        paths.Add(root.Name);
      else
        paths.AddRange(
          (root.Children ?? [])
            .Select(child => child.Name)
            .Where(name =>
              !endGroups.Contains(name)
              && !(flushed.Length > 0 && BarrelPieces.Contains(name))
              && !(flushN && name == "JointN")
              && !(flushS && name == "JointS")
            )
            .Select(name => $"{Barrel}/{name}")
        );
    if (flushed.Length > 0)
      paths.Add($"{Barrel}/Barrel{flushed}");
    AddEnd(paths, "N", lipN, Of(ends, true), flushN);
    AddEnd(paths, "S", lipS, Of(ends, false), flushS);
    return PathCache[key] = [.. paths];
  }

  private static void AddEnd(
    List<string> paths,
    string end,
    string lip,
    EndState state,
    bool flush
  ) {
    string group = flush ? $"{Barrel}/Flush{end}" : Barrel;
    paths.Add($"{group}/End{end}{lip}");
    paths.Add($"{group}/End{end}Joint");
    if (state == EndState.Keyed)
      paths.Add($"{group}/Key{end}");
  }

  /// <summary>The one turning part a cell of <paramref name="block"/> shows with <paramref name="ends"/>.</summary>
  internal static IReadOnlyList<TurningPart> Parts(
    ICoreAPI api,
    Block block,
    byte ends
  ) => [new TurningPart(Paths(api, block, ends))];
}
