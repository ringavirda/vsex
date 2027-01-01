using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Rendering;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Structures.Furnaces.HollowFire;

/// <summary>What the hollow fire draws and puffs: the coke group by fill, the stock laid on its seven anchors at true
/// size and at its heat, the mesh key, and the leak and door puffs the lit fire sends out. Pure; the block entity
/// carries the results to the client.</summary>
public static class HollowFireMesh {
  /// <summary>One piece lying in a place, with the heat the client last read on it.</summary>
  /// <param name="Place">The place it lies in.</param>
  /// <param name="Code">The item's code, so two items of one form never share a mesh.</param>
  /// <param name="Piece">The piece at its stage; null for an item that is not mill stock.</param>
  /// <param name="TempC">Its temperature, in C.</param>
  /// <param name="Layer">Which layer of the place's pile it is, 0 the bottom one.</param>
  /// <param name="Seat">Where it sits in the place's grid; null lays it centred on the anchor, <paramref name="Layer"/>
  /// pieces of its own thickness up.</param>
  public readonly record struct Laid(
    Place Place,
    string Code,
    WorkPiece? Piece,
    float TempC,
    int Layer = 0,
    Seat? Seat = null
  );

  /// <summary>One emission at one anchor.</summary>
  /// <param name="At">The anchor in the principal's voxels, before the structure's turn.</param>
  /// <param name="Smoke">Smoke particles in the emission.</param>
  /// <param name="Tongues">Flame tongues in the emission.</param>
  /// <param name="Spread">How far either side of <paramref name="At"/> along the hollow the tongues start, in voxels.</param>
  /// <param name="Door">Whether it is a lifted leaf's burst out of that leaf's opening, not a leak up the face.</param>
  /// <param name="Via">For a door burst, the leaf's flame anchor the burst travels toward from <paramref name="At"/>; null for a leak.</param>
  public readonly record struct Puff(
    Vec3f At,
    int Smoke,
    int Tongues,
    float Spread,
    bool Door,
    Vec3f? Via = null
  );

  /// <summary>Voxels along the hollow either side of a leaf's leak anchor over which its flame tongues start.</summary>
  public const float LeafSpread = 8f;

  /// <summary>Voxels either side of the joint's anchor over which its flame tongues start.</summary>
  public const float JointSpread = 1f;

  /// <summary>The centre of each place's bed anchor, in the principal's voxels, indexed by <see cref="Place"/>: the
  /// <c>Bed/*</c> anchors of the shape. The height is the bed's surface.</summary>
  public static readonly Vec3f[] PlaceAnchors =
  [
    new(-4.5f, 20f, 14.25f),
    new(-4.5f, 20f, 24.25f),
    new(20.5f, 20f, 14.25f),
    new(20.5f, 20f, 24.25f),
    new(8f, 20f, 14.25f),
    new(8f, 20f, 24.25f),
    new(8f, 20f, 19.25f),
  ];

  /// <summary>Where a lifted leaf's burst starts: inside the hollow over the fire's centre, above the coke, in the principal's voxels.</summary>
  public static readonly Vec3f FireCentre = new(8f, 21f, 18.5f);

  /// <summary>The mouth in the roof the flame of a fire on a stack goes up by, in the principal's voxels.</summary>
  public static readonly Vec3f FlueMouth = new(8f, 28.5f, 18.5f);

  /// <summary>The life given to a tongue bound for <see cref="FlueMouth"/>, in seconds; it lives
  /// <see cref="GapVent.LifeFactor"/> times as long.</summary>
  public const float MouthLife = 0.25f;

  /// <summary>How far over and under its anchor a door burst starts, in blocks.</summary>
  public const float BurstRise = 0.1f;

  /// <summary>The rise in blocks per second of a tongue bound for <see cref="FlueMouth"/>, with no gravity on it: the
  /// fastest from the highest start is at the mouth when its life ends.</summary>
  public static (float Min, float Max) MouthSpeeds {
    get {
      float max =
        (((FlueMouth.Y - FireCentre.Y) / 16f) - BurstRise)
        / (MouthLife * GapVent.LifeFactor);
      return (max / 2f, max);
    }
  }

  /// <summary>The corners, in the principal's voxels, of the box before the clear cleaning opening a blown fire's sparks
  /// start in.</summary>
  public static readonly Vec3f OpeningLow = new(4f, 12f, 30.5f),
    OpeningHigh = new(12f, 17f, 31.5f);

  /// <summary>The corners, in the principal's voxels, of the box over the fuel surface the small sparks start in.</summary>
  public static readonly Vec3f SparkLow = new(4f, 19f, 10f),
    SparkHigh = new(12f, 19.5f, 27f);

  /// <summary>The <c>Flame/West</c> and <c>Flame/East</c> anchors a lifted leaf's burst leaves by, in the principal's voxels.</summary>
  public static readonly Vec3f FlameWest = new(-2f, 26f, 32f),
    FlameEast = new(18f, 26f, 32f);

  /// <summary>The <c>Leak/West</c>, <c>Leak/East</c> and <c>Leak</c> (the joint) anchors, in the principal's voxels.</summary>
  public static readonly Vec3f LeakWest = new(-2f, 27.2f, 31.75f),
    LeakEast = new(18f, 27.2f, 31.75f),
    LeakJoint = new(8f, 27.2f, 31.75f);

  /// <summary>Whole coke in the heap: 0 to <see cref="CokeCapacity"/>, a part of one counting as one.</summary>
  public static int Fill(float coke) =>
    Math.Clamp((int)Math.Ceiling(coke - 1e-4f), 0, CokeCapacity);

  /// <summary>The shape group that draws the heap: <c>Coke/Empty</c> at fill 0, <c>Coke/Low</c> at 1 to 4,
  /// <c>Coke/Full</c> at 5 to 8; lit, <c>Coke/Lit/Low</c> or <c>Coke/Lit/Full</c>, and an empty heap stays
  /// <c>Coke/Empty</c>.</summary>
  public static string CokeGroup(float coke, bool lit) {
    int fill = Fill(coke);
    if (fill == 0)
      return "Coke/Empty";
    string size = fill <= CokeCapacity / 2 ? "Low" : "Full";
    return lit ? $"Coke/Lit/{size}" : $"Coke/{size}";
  }

  /// <summary>The key a piece's built stage is shared under: its item, its geometry and its heat band.</summary>
  public static string StageKey(Laid piece) =>
    string.Concat(
      piece.Code,
      "|",
      piece.Piece == null ? "" : StockMesh.CacheKey(piece.Piece),
      "|",
      HeatGlow.Band(piece.TempC).ToString(CultureInfo.InvariantCulture)
    );

  /// <summary>The cache key of what the fire shows: the coke group, whether it is lit, and each piece's place, item,
  /// geometry and temperature band.</summary>
  public static string Key(float coke, bool lit, IEnumerable<Laid> laid) =>
    string.Concat(
      CokeGroup(coke, lit),
      "|",
      lit ? "lit" : "cold",
      "|",
      string.Join(
        ';',
        laid.Select(p =>
          string.Concat(
            ((int)p.Place).ToString(CultureInfo.InvariantCulture),
            ".",
            p.Layer.ToString(CultureInfo.InvariantCulture),
            ":",
            p.Code,
            ":",
            p.Piece == null ? "item" : StockMesh.CacheKey(p.Piece),
            ":",
            p.Seat is { } seat
              ? string.Create(
                CultureInfo.InvariantCulture,
                $"{seat.Rise},{seat.X},{seat.Z},{seat.Turned},{seat.Yaw}"
              )
              : "",
            ":",
            HeatGlow.Band(p.TempC).ToString(CultureInfo.InvariantCulture)
          )
        )
      )
    );

  /// <summary>Lays <paramref name="stage"/> flat on <paramref name="place"/>'s anchor along x, its length turned from z
  /// to x, its underside on the bed, and its vertices glowing as <see cref="HeatGlow.Set"/> gives at
  /// <paramref name="tempC"/>.</summary>
  /// <param name="stage">The piece's mesh from <c>ItemStockPiece.MeshFor</c>: block units, length along z. Not changed.</param>
  /// <param name="rise">Height of the layers under it, in voxels.</param>
  /// <param name="offsetX">Along the hollow from the anchor, in voxels.</param>
  /// <param name="offsetZ">Across the hollow from the anchor, in voxels.</param>
  /// <param name="turned">Whether its length lies across the hollow, not along it.</param>
  /// <param name="byExtent">Whether the stage's longer side, not its z, is its length: an item's own shape.</param>
  /// <param name="yaw">Degrees it is turned about its own centre, after it is laid along or across the hollow.</param>
  /// <returns>A new mesh in the principal's frame, in block units.</returns>
  public static MeshData Lay(
    MeshData stage,
    Place place,
    float tempC,
    float rise = 0f,
    float offsetX = 0f,
    float offsetZ = 0f,
    bool turned = false,
    bool byExtent = false,
    float yaw = 0f
  ) {
    MeshData mesh = stage.Clone();
    bool lengthOnZ = true;
    if (byExtent) {
      (float lx, float hx, float lz, float hz) = (
        float.MaxValue,
        float.MinValue,
        float.MaxValue,
        float.MinValue
      );
      for (int i = 0; i < mesh.VerticesCount; i++) {
        lx = Math.Min(lx, mesh.xyz[i * 3]);
        hx = Math.Max(hx, mesh.xyz[i * 3]);
        lz = Math.Min(lz, mesh.xyz[i * 3 + 2]);
        hz = Math.Max(hz, mesh.xyz[i * 3 + 2]);
      }
      lengthOnZ = hz - lz > hx - lx;
    }
    if (lengthOnZ != turned)
      mesh.Rotate(new Vec3f(0.5f, 0f, 0.5f), 0f, GameMath.PIHALF, 0f);
    if (yaw != 0f)
      mesh.Rotate(new Vec3f(0.5f, 0f, 0.5f), 0f, yaw * GameMath.DEG2RAD, 0f);

    float minX = float.MaxValue,
      maxX = float.MinValue,
      minY = float.MaxValue,
      minZ = float.MaxValue,
      maxZ = float.MinValue;
    for (int i = 0; i < mesh.VerticesCount; i++) {
      minX = Math.Min(minX, mesh.xyz[i * 3]);
      maxX = Math.Max(maxX, mesh.xyz[i * 3]);
      minY = Math.Min(minY, mesh.xyz[i * 3 + 1]);
      minZ = Math.Min(minZ, mesh.xyz[i * 3 + 2]);
      maxZ = Math.Max(maxZ, mesh.xyz[i * 3 + 2]);
    }
    Vec3f at = PlaceAnchors[(int)place];
    mesh.Translate(
      (at.X + offsetX) / 16f - (minX + maxX) / 2f,
      (at.Y + rise) / 16f - minY,
      (at.Z + offsetZ) / 16f - (minZ + maxZ) / 2f
    );

    HeatGlow.Set(mesh, tempC);
    return mesh;
  }

  /// <summary>Every piece laid on its anchor, as one mesh.</summary>
  /// <param name="stageOf">The mesh of a piece at its stage, as <c>ItemStockPiece.ChunkMeshFor</c> gives it with the
  /// piece's temperature; null leaves the piece undrawn.</param>
  /// <returns>Null when nothing is drawn.</returns>
  public static MeshData? Build(
    IEnumerable<Laid> laid,
    System.Func<Laid, MeshData?> stageOf
  ) {
    MeshData? all = null;
    foreach (Laid piece in laid) {
      if (stageOf(piece) is not { } stage)
        continue;
      MeshData placed = piece.Seat is { } seat
        ? Lay(
          stage,
          piece.Place,
          piece.TempC,
          seat.Rise,
          seat.X,
          seat.Z,
          seat.Turned,
          piece.Piece == null,
          seat.Yaw
        )
        : Lay(
          stage,
          piece.Place,
          piece.TempC,
          piece.Layer * (piece.Piece?.Thickness ?? 0f),
          byExtent: piece.Piece == null
        );
      if (all == null)
        all = placed;
      else
        all.AddMeshData(placed);
    }
    return all;
  }

  /// <summary><see cref="Build"/> turned with <paramref name="block"/>'s shape, as the block's own groups are.</summary>
  /// <returns>Null when nothing is drawn.</returns>
  public static MeshData? BuildTurned(
    Block block,
    IEnumerable<Laid> laid,
    System.Func<Laid, MeshData?> stageOf
  ) {
    MeshData? mesh = Build(laid, stageOf);
    ExMesh.RotateByShape(mesh, block);
    return mesh;
  }

  /// <summary>What a lit fire sends out: for each leaf shut, a leak at its anchor with <see cref="LeakCounts"/>, and
  /// at the joint while either leaf is shut; for each leaf lifted, a burst from <see cref="FireCentre"/> toward its
  /// flame anchor in place of its leak, with 2 smoke and a leak's flame tongues, at most 2. Nothing while unlit.</summary>
  public static List<Puff> Puffs(
    bool lit,
    bool westLifted,
    bool eastLifted,
    float blast,
    bool onStack = false
  ) {
    var puffs = new List<Puff>();
    if (!lit)
      return puffs;

    Leak leak = LeakCounts(blast);
    int tongues = Math.Min(leak.Tongues, 2);
    if (onStack) {
      puffs.Add(
        new Puff(FireCentre, 0, Math.Max(1, tongues), 1f, true, FlueMouth)
      );
      return puffs;
    }
    if (westLifted)
      puffs.Add(new Puff(FireCentre, 2, tongues, 1f, true, FlameWest));
    else
      puffs.Add(
        new Puff(LeakWest, leak.Smoke, leak.Tongues, LeafSpread, false)
      );
    if (eastLifted)
      puffs.Add(new Puff(FireCentre, 2, tongues, 1f, true, FlameEast));
    else
      puffs.Add(
        new Puff(LeakEast, leak.Smoke, leak.Tongues, LeafSpread, false)
      );
    if (!westLifted || !eastLifted)
      puffs.Add(
        new Puff(LeakJoint, leak.Smoke, leak.Tongues, JointSpread, false)
      );
    return puffs;
  }

  /// <summary>A point in the principal's voxels as a world position, turned about the cell's centre by the structure.</summary>
  /// <param name="principal">The principal cell's position.</param>
  /// <param name="voxels">The point, 16 to a block, in the principal's frame.</param>
  /// <param name="angle">The structure's turn, in degrees.</param>
  public static Vec3d WorldAt(BlockPos principal, Vec3f voxels, int angle) {
    (double x, double z) = ExOrientation.RotateXZ(
      voxels.X / 16.0 - 0.5,
      voxels.Z / 16.0 - 0.5,
      angle
    );
    return new Vec3d(
      principal.X + x + 0.5,
      principal.Y + voxels.Y / 16.0,
      principal.Z + z + 0.5
    );
  }

  /// <summary>A direction in the principal's frame as a world direction, turned by the structure.</summary>
  public static Vec3d TurnDir(double x, double y, double z, int angle) {
    (double tx, double tz) = ExOrientation.RotateXZ(x, z, angle);
    return new Vec3d(tx, y, tz);
  }
}
