using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The see-through preview of every released block placed whole draws the faces the standing block draws
/// once its last required stage is paid and it stands idle, each in the same place and texture, in every turn and hand.</summary>
[Collection(HarmonyCollection.Name)]
public class GhostMeshGuards(ITestOutputHelper output) {
  // In voxels.
  private const double Tolerance = 0.01;

  /// <summary>Blocks whose preview rightly differs from what stands, by code without the variant parts, with the
  /// reason.</summary>
  private static readonly Dictionary<string, string> Exempt = [];

  /// <summary>One face of a mesh: its corners in voxels and their texture places.</summary>
  public sealed record DrawnFace(double[] Corners, float[] Uv) {
    public (int X, int Y, int Z) Cell { get; } =
      (Mean(Corners, 0), Mean(Corners, 1), Mean(Corners, 2));

    private static int Mean(double[] corners, int axis) =>
      (int)
        Math.Floor(
          (
            corners[axis]
            + corners[axis + 3]
            + corners[axis + 6]
            + corners[axis + 9]
          ) / 4
        );

    public bool StandsAt(DrawnFace other) =>
      Corners
        .Zip(other.Corners, (a, b) => Math.Abs(a - b))
        .All(d => d <= Tolerance);

    public bool Wears(DrawnFace other) =>
      Uv.Zip(other.Uv, (a, b) => Math.Abs(a - b)).All(d => d < 1e-4);
  }

  private static List<DrawnFace> Faces(IEnumerable<MeshData> meshes) =>
    [
      .. meshes.SelectMany(mesh =>
        Enumerable
          .Range(0, mesh.VerticesCount / 4)
          .Select(face => new DrawnFace(
            [.. mesh.xyz.Skip(face * 12).Take(12).Select(v => v * 16.0)],
            [.. mesh.Uv.Skip(face * 8).Take(8)]
          ))
      ),
    ];

  /// <summary>What <paramref name="ghost"/> and <paramref name="placed"/> draw apart, a line a kind of difference;
  /// empty when each face of one has its own face of the other.</summary>
  public static List<string> Apart(
    List<DrawnFace> ghost,
    List<DrawnFace> placed,
    Func<IEnumerable<(string Name, List<DrawnFace> Faces)>> elements
  ) {
    Dictionary<(int, int, int), List<DrawnFace>> left = placed
      .GroupBy(f => f.Cell)
      .ToDictionary(g => g.Key, g => g.ToList());
    List<DrawnFace> extra = [];
    List<DrawnFace> otherTexture = [];
    foreach (DrawnFace face in ghost) {
      List<DrawnFace>[] near =
      [
        .. from x in Enumerable.Range(face.Cell.X - 1, 3)
        from y in Enumerable.Range(face.Cell.Y - 1, 3)
        from z in Enumerable.Range(face.Cell.Z - 1, 3)
        where left.ContainsKey((x, y, z))
        select left[(x, y, z)],
      ];
      DrawnFace[] there =
      [
        .. near.SelectMany(cell => cell).Where(face.StandsAt),
      ];
      if (there.Length == 0) {
        extra.Add(face);
        continue;
      }
      DrawnFace match = there.FirstOrDefault(face.Wears) ?? there[0];
      if (!face.Wears(match))
        otherTexture.Add(face);
      foreach (List<DrawnFace> cell in near)
        if (cell.Remove(match))
          break;
    }
    List<string> found = [];
    void Tell(string what, List<DrawnFace> faces) {
      if (faces.Count > 0)
        found.Add(
          $"{faces.Count} faces {what}, {Bounds(faces)}, of "
            + string.Join(
              ' ',
              elements()
                .Where(e => e.Faces.Any(f => faces.Any(f.StandsAt)))
                .Select(e => e.Name)
            )
        );
    }
    Tell("only in the ghost", extra);
    Tell("only in the placed", [.. left.Values.SelectMany(f => f)]);
    Tell("of another texture", otherTexture);
    return found;
  }

  /// <summary>The faces of each element of the block's shape two levels down, each where the shape draws it.</summary>
  private static IEnumerable<(string Name, List<DrawnFace> Faces)> Elements(
    TestWorld world,
    Block block
  ) {
    Shape shape = ExMeshCache.LoadShape(
      world.ClientApi,
      ExMeshCache.ShapePathOf(block)
    )!;
    foreach (
      string name in shape.Elements.SelectMany(root =>
        (root.Children ?? [])
          .Select(child => $"{root.Name}/{child.Name}")
          .Prepend(root.Name)
      )
    ) {
      world.ClientApi.Tesselator.TesselateShape(
        block,
        ExShapeElements.Pruned(
          shape,
          name.Contains('/') ? [name + "/*"] : [name]
        ),
        out MeshData mesh
      );
      ExMesh.RotateByShape(mesh, block);
      yield return (name, Faces([mesh]));
    }
  }

  private static string Bounds(List<DrawnFace> faces) =>
    string.Join(
      ' ',
      Enumerable
        .Range(0, 3)
        .Select(axis => {
          double[] at =
          [
            .. faces.SelectMany(f => f.Corners.Where((_, i) => i % 3 == axis)),
          ];
          return $"{"xyz"[axis]} {at.Min():0.##}..{at.Max():0.##}";
        })
    );

  private static string Key(Block block) =>
    $"{block.Code.Domain}:{block.CodeWithoutParts(block.Variant.Count)}"
    + (block.Variant["type"] is { } type ? $"-{type}" : "");

  private static bool Released(Block block) =>
    !IiexReleases.LaterCodes.Any(w => WildcardUtil.Match(w, block.Code.Path));

  /// <summary>The meshes the game draws for <paramref name="block"/> put down from <paramref name="stack"/> with
  /// every required stage paid, at rest.</summary>
  private static List<DrawnFace> Placed(
    TestWorld world,
    Block block,
    ItemStack stack,
    BlockPos at,
    List<string> found
  ) {
    world.Accessor.SetBlock(block.BlockId, at, stack);
    if (
      world.GetBlockEntity(at)?.GetBehavior<ExRightClickConstructable>() is { StageCount: > 0 } construction
    ) {
      int lastRequired = Array.FindLastIndex(
        StructureBreaks.Rcc(construction).Stages,
        stage => !stage.Optional
      );
      StructureBreaks.Pay(
        world,
        at,
        block,
        construction,
        lastRequired,
        StructureBreaks.Payment.CreativeWithCtrl,
        []
      );
      if (construction.CurrentCompletedStage != lastRequired)
        found.Add($"{block.Code}: its last stage is not paid");
    }
    if (world.StandingTwin(at) is { } twin)
      world.StepClientFrames(1f / 30f, 3, twin);
    DrawnCell cell = DrawnCell.WithParts(world, at);
    if ((cell.Threw ?? cell.BlockMeshThrew) is { } threw)
      found.Add($"{block.Code}: threw {threw.GetType().Name} {threw.Message}");
    if (cell.AnimatorDraws)
      found.Add($"{block.Code}: an animator draws it");
    return Faces(cell.Meshes.Select(m => m.Mesh));
  }

  /// <summary>The textures the part standing at <paramref name="at"/> was paid in.</summary>
  private static PaidTextures Paid(TestWorld world, BlockPos at, Block shown) {
    ExRightClickConstructable? construction = world
      .GetBlockEntity(at)
      ?.GetBehavior<ExRightClickConstructable>();
    var bindings =
      shown
        .BlockEntityBehaviors?.FirstOrDefault(b =>
          b.Name == nameof(ExRightClickConstructable)
        )
        ?.properties?["paidTextures"].AsObject<Dictionary<string, string>>(null)
      ?? [];
    return PaidTextures.Of(
      bindings,
      bindings
        .Values.SelectMany(t => Regex.Matches(t, @"\{(\w+)\}"))
        .Select(m => m.Groups[1].Value)
        .Distinct()
        .Where(key => construction?.StoredVariant(key) != null)
        .ToDictionary(key => key, key => construction!.StoredVariant(key)!),
      shown
    );
  }

  private static ItemStack[] Stacks(Block block) =>
    [
      new ItemStack(block),
      .. (block.CreativeInventoryStacks ?? [])
        .SelectMany(tab => tab.Stacks)
        .Where(s => s.Attributes?.Exists == true)
        .Select(s => new ItemStack(block)
        {
          Attributes = (ITreeAttribute)s.Attributes.ToAttribute(),
        }),
    ];

  // Fails when Apart misses a face drawn on one side alone, a moved one or one in another texture.
  [Theory]
  [PlantedDefect(typeof(GhostMeshGuards), nameof(Apart))]
  [InlineData(0, 0f, 0)]
  [InlineData(0, 0.5f, 1)]
  [InlineData(4, 0f, 2)]
  public void A_face_drawn_apart_is_told(double moved, float uv, int lines) {
    static DrawnFace Face(double x, float u) =>
      new(
        [x, 0, 0, x + 1, 0, 0, x + 1, 1, 0, x, 1, 0],
        [u, 0, u, 0, u, 0, u, 0]
      );
    Assert.Equal(
      lines,
      Apart([Face(moved, uv)], [Face(0, 0f)], () => []).Count
    );
  }

  [Fact]
  public void A_ghost_draws_the_faces_of_the_block_it_places() {
    TestWorld world = BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare
    );
    world.ClientTesselates = true;
    world.DrawTesselator.Textures.ByFile = true;
    world.SpawnInitializesBeforeRegistering = true;
    TestPlayer player = world.Player("placer");
    var sites = new BlockLaws.Sites();
    var found = new List<string>();
    var excused = new HashSet<string>();
    long faces = 0;
    int machines = 0;
    foreach (
      IGrouping<string, Block> machine in BlockLaws
        .Blocktypes(world, "iiex")
        .SelectMany(g => g)
        .Where(b =>
          b is not BlockStructureFiller
          && MegablockFootprint.Of(b) != null
          && Released(b)
        )
        .GroupBy(Key)
    ) {
      machines++;
      long before = faces;
      Block held = machine.First();
      Dictionary<Block, bool> stands = MegablockStands
        .Of(world.World, held, new BlockPos(0, 0, 0))
        .DistinctBy(s => s.Block)
        .ToDictionary(s => s.Block, s => s.Mirrored);
      foreach (Block block in machine) {
        Block shown = block;
        if (stands.ContainsKey(block)) {
          MegablockStands.Choose(world.World, player.Player, held, block);
          shown = MegablockStands.Shown(
            world.World,
            player.Player,
            held,
            new BlockSelection {
              Position = new BlockPos(0, 0, 0),
              Face = BlockFacing.UP,
              HitPosition = new Vec3d(0.5, 1, 0.5),
            }
          )!;
        }
        foreach (ItemStack stack in Stacks(block)) {
          BlockPos at = sites.Next();
          List<DrawnFace> placed = Placed(world, block, stack, at, found);
          // A stack that names no brick is paid in the one the payment brings.
          List<DrawnFace> ghost = Faces([
            HandAssemblyClient.GhostMesh(
              world.ClientApi,
              shown,
              stack.Attributes.Count == 0
                ? Paid(world, at, shown)
                : PaidTextures.OfStack(shown, stack)
            ),
          ]);
          faces += ghost.Count;
          if (ghost.Count == 0)
            found.Add($"{block.Code}: the ghost draws nothing");
          foreach (
            string line in Apart(ghost, placed, () => Elements(world, block))
          )
            if (Exempt.ContainsKey(machine.Key))
              excused.Add(machine.Key);
            else
              found.Add(
                $"{block.Code} {stack.Attributes.ToJsonToken()}: {line}"
              );
        }
      }
      output.WriteLine(
        $"{machine.Key}: {machine.Count()} variants, {stands.Count} stands, "
          + $"{stands.Values.Count(m => m)} mirrored, {faces - before} faces"
      );
    }
    output.WriteLine($"{machines} blocks judged, {faces} faces compared");
    foreach (string line in found)
      output.WriteLine("  " + line);

    Premise.NotEmpty(Enumerable.Repeat(0, machines), "blocks placed whole");
    Assert.Equal(Exempt.Keys.Order(), excused.Order());
    Assert.True(found.Count == 0, string.Join("\n", found));
  }
}
