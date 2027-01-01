using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Pipes.Segments;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ghosts of the pieces put together by hand against what the world draws at the cell once the click
/// is answered.</summary>
[Collection(IiexWorldCollection.Name)]
public class HandLaidGhostGuards(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  // Code wildcards of the blocks another act makes: the runner put down against a level run, the shaft a pulley or
  // a line gear is fitted on, and the flue junction with a side closed by the trowel.
  private static readonly string[] OtherClick =
  [
    "molten-canal-slope-*",
    "mpenergy-shaft-pulley*",
    "mpenergy-shaft-linegear*",
    "@flue-junction-[a-z0-9]+-(?!neswud$)[neswud]+",
  ];

  private IEnumerable<Block> Pieces() =>
    _world.World.Blocks.Where(b =>
      b?.Code?.Domain == "iiex"
      && HandAssemblySpec.Of(b) != null
      && !IiexReleases.LaterCodes.Any(c => WildcardUtil.Match(c, b.Code.Path))
    );

  private static BlockSelection Aim(BlockPos at, BlockFacing face) =>
    new() {
      Position = at.Copy(),
      Face = face,
      HitPosition = new Vec3d(
        0.5 + 0.5 * face.Normalf.X,
        0.5 + 0.5 * face.Normalf.Y,
        0.5 + 0.5 * face.Normalf.Z
      ),
    };

  private TestPlayer Player(BlockPos cell, ItemStack held, string? tool) {
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Creative;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 1, cell.Z + 2.5);
    player.Hotbar[0].Itemstack = held;
    if (tool != null)
      player.OffHandSlot.Itemstack = _world
        .World.Items.Where(i =>
          i?.Code != null && WildcardUtil.Match(new AssetLocation(tool), i.Code)
        )
        .Select(i => new ItemStack(i))
        .FirstOrDefault();
    return player;
  }

  // A sixteenth or a thirty-second of a block falls on no rounding edge once moved by this.
  private const double OffEdge = 0.0017;

  // Every corner of a mesh as its place in the cell and its place on the texture sheet.
  private static HashSet<string> Corners(IEnumerable<MeshData> meshes) =>
    [
      .. meshes.SelectMany(m =>
        Enumerable
          .Range(0, m.VerticesCount)
          .Select(v =>
            string.Join(
              ' ',
              new[]
              {
                m.xyz[3 * v],
                m.xyz[3 * v + 1],
                m.xyz[3 * v + 2],
                m.Uv[2 * v],
                m.Uv[2 * v + 1],
              }.Select(c => Math.Round(c + OffEdge, 2) + 0.0)
            )
          )
      ),
    ];

  // The corners the cell draws now, the parts that turn on a run at rest among them.
  private HashSet<string> Drawn(BlockPos cell) {
    if (_world.StandingTwin(cell) is { } old)
      _world.ReleaseClientTwin(old);
    DrawnCell still = DrawnCell.WithParts(_world, cell);
    if (still.Threw != null)
      throw still.Threw;
    return Corners(
      still
        .Meshes.Select(m => m.Mesh)
        .Concat(
          _world
            .StandingTwin(cell)
            ?.GetBehavior<BEBehaviorTurningParts>()
            ?.Instances.Where(i => i.Drawn != null)
            .Select(i => DrawnCell.Placed(i.Drawn!).Mesh)
            ?? []
        )
    );
  }

  // The caps of a canal's ends no other canal meets and the supports a pipe takes from the blocks beside it: the
  // ghost shows the piece alone and leaves them out.
  private HashSet<string> FromAround(Block block, BlockPos cell) =>
    block switch {
      BlockMoltenCanal canal => Corners(
        BlockFacing
          .HORIZONTALS.Where(canal.HasConnectorAt)
          .Select(face =>
            MoltenMeshes.TesselateEndCap(
              _world.ClientApi,
              _world.DrawTesselator,
              block,
              face
            )
          )
          .OfType<MeshData>()
      ),
      BlockPipe => Corners(
        CastPipeSupports.Meshes(
          _world.ClientApi,
          _world.DrawTesselator,
          block,
          _world.World.BlockAccessor,
          cell
        )
      ),
      _ => [],
    };

  // The preview of a block about to stand in the cell.
  private HashSet<string> Shown(Block block, BlockPos cell) =>
    (block as IHandAssemblyPart)?.LaidGhost(_world.ClientApi, cell)
      is { Count: > 0 } laid
      ? Fitted(laid)
      : Corners([
        HandAssemblyClient.GhostMesh(_world.ClientApi.Tesselator, block),
      ]);

  // Lays the piece by hand against a rock, first on the face given; null when no click offers it.
  private BlockPos? Laid(Block piece, BlockPos rockAt, BlockFacing first) {
    IBlockAccessor blocks = _world.World.BlockAccessor;
    foreach (BlockFacing face in BlockFacing.ALLFACES.OrderBy(f => f != first)) {
      blocks.SetBlock(
        _world.World.GetBlock(new AssetLocation("game:rock-granite")).Id,
        rockAt
      );
      BlockSelection aim = Aim(rockAt, face);
      TestPlayer player = Player(
        rockAt,
        new ItemStack(piece),
        HandAssemblySpec.Of(piece)!.Tool
      );
      BlockPos cell = HandAssemblyTarget.Resolve(blocks, aim, piece).Cell;
      if (
        !HandAssemblyCandidates
          .Of(_world.World, player.Player, piece, aim)
          .Any(c => c.Block == piece)
      )
        continue;
      HandAssemblyServer.Fix(
        _world.World,
        player.Player,
        FixOf(rockAt, aim, piece, piece)
      );
      if (blocks.GetBlock(cell) == piece)
        return cell;
      blocks.SetBlock(0, cell);
    }
    return null;
  }

  private static AssemblyFix FixOf(
    BlockPos at,
    BlockSelection aim,
    Block part,
    Block candidate
  ) =>
    new() {
      X = at.X,
      Y = at.Y,
      Z = at.Z,
      Dimension = at.dimension,
      Face = aim.Face.Index,
      HitX = aim.HitPosition.X,
      HitY = aim.HitPosition.Y,
      HitZ = aim.HitPosition.Z,
      PartCode = part.Code.ToString(),
      CandidateCode = candidate.Code.ToString(),
    };

  // What a bevel junction draws besides its gears: its own bar, lips and hanger come with the first gear and change
  // with each one after.
  private HashSet<string> Hanger(BlockPos cell) {
    if (
      _world.World.BlockAccessor.GetBlockEntity(cell)
        is not BlockEntityCastIronBevel junction
      || junction.Plan() is not { } plan
    )
      return [];
    string? axis = junction.Orientation;
    return Corners(
      EnergyMeshes.TesselateJunction(
        _world.ClientApi,
        _world.DrawTesselator,
        junction.Block,
        [
          .. BevelJunction
            .Parts(
              plan,
              axis,
              ShaftSupports.DrawsNest(_world.World.BlockAccessor, cell, axis),
              throughGear: false
            )
            .Where(p => p.Keep[0] != "HubS/*"),
        ]
      )
    );
  }

  private static HashSet<string> Fitted(IReadOnlyList<HandFitMesh>? parts) =>
    Corners(
      (parts ?? []).Select(part => {
        MeshData mesh = part.Mesh.Clone();
        mesh.MatrixTransform(
          HandAssemblyClient.GhostModel(
            part.Place.X,
            part.Place.Y,
            part.Place.Z,
            part.Frame
          )
        );
        return mesh;
      })
    );

  // What a fit draws against its ghost: every corner of the ghost is drawn, and none is new that the ghost lacks.
  public static string? Differs(
    string what,
    HashSet<string> ghost,
    HashSet<string> before,
    HashSet<string> after,
    HashSet<string> beside
  ) {
    int gone = ghost.Except(after).Count();
    int more = after.Except(before).Except(ghost).Except(beside).Count();
    return gone + more > 0 || ghost.Count == 0
      ? $"{what}: {ghost.Count} corners shown, {gone} not drawn, {more} drawn and not shown"
      : null;
  }

  // Fails when Differs misses a corner the ghost alone shows, one it does not show, or an empty ghost.
  [Theory]
  [PlantedDefect(typeof(HandLaidGhostGuards), nameof(Differs))]
  [InlineData("a b", "a b c", false)]
  [InlineData("a b", "a c", true)]
  [InlineData("a", "a b c", true)]
  [InlineData("", "c", true)]
  public void A_corner_drawn_apart_is_told(
    string ghost,
    string after,
    bool told
  ) {
    static HashSet<string> Set(string corners) =>
      [.. corners.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    Assert.Equal(
      told,
      Differs("planted", Set(ghost), Set("c"), Set(after), []) != null
    );
  }

  // Fails when a piece laid by hand stands as another block than its ghost or is drawn in another shape, turn or
  // texture (mutant: HandAssemblyClient.GhostMesh moves the mesh by a tenth of a block).
  [Fact]
  public void A_piece_laid_by_hand_is_drawn_as_its_ghost() {
    bool tesselates = _world.ClientTesselates;
    _world.ClientTesselates = true;
    var found = new List<string>();
    var laid = new HashSet<string>();
    IBlockAccessor blocks = _world.World.BlockAccessor;
    Block floor = _world.World.GetBlock(
      new AssetLocation("game:rock-granite")
    )!;
    try {
      foreach (Block part in Pieces())
        foreach (Block stands in new[] { floor, part })
          foreach (BlockFacing face in BlockFacing.ALLFACES) {
            BlockPos at = shared.Cell(8);
            blocks.SetBlock(stands.Id, at);
            BlockSelection aim = Aim(at, face);
            HandAssemblySpec spec = HandAssemblySpec.Of(part)!;
            TestPlayer player = Player(at, new ItemStack(part), spec.Tool);
            BlockPos cell = HandAssemblyTarget.Resolve(blocks, aim, part).Cell;
            foreach (
              AssemblyCandidate shown in HandAssemblyCandidates.Of(
                _world.World,
                player.Player,
                part,
                aim
              )
            ) {
              if (!laid.Add(shown.Block.Code.ToString()))
                continue;
              HashSet<string> ghost = Shown(shown.Block, cell);
              AssemblyResult? refused = HandAssemblyServer.Fix(
                _world.World,
                player.Player,
                FixOf(at, aim, part, shown.Block)
              );
              if (blocks.GetBlock(cell) != shown.Block) {
                found.Add(
                  $"{shown.Block.Code}: stands as {blocks.GetBlock(cell).Code} {refused?.Code}"
                );
                blocks.SetBlock(0, cell);
                continue;
              }
              HashSet<string> drawn = Drawn(cell);
              int gone = ghost.Except(drawn).Count();
              int more = drawn
                .Except(ghost)
                .Except(FromAround(shown.Block, cell))
                .Count();
              if (gone + more > 0 || ghost.Count == 0)
                found.Add(
                  $"{shown.Block.Code}: {ghost.Count} corners shown, {gone} not drawn, {more} drawn and not shown"
                );
              blocks.SetBlock(0, cell);
            }
            blocks.SetBlock(0, at);
            shared.ReleaseLast();
          }
    } finally {
      _world.ClientTesselates = tesselates;
    }

    Premise.NotEmpty(laid, "pieces laid by hand");
    found.AddRange(
      Pieces()
        .Where(b => !OtherClick.Any(c => WildcardUtil.Match(c, b.Code.Path)))
        .Select(b => b.Code.ToString())
        .Except(laid)
        .Select(code => $"{code}: no click laid it")
    );
    Assert.True(found.Count == 0, string.Join(" | ", found));
  }

  // Fails when the cap, the pulley, the line gear or the bevel gear a click fits is drawn in another place, turn or
  // texture than its ghost (mutant: HandAssemblyClient.GhostModel moves the part by a tenth of a block).
  [Fact]
  public void A_part_fitted_by_hand_is_drawn_as_its_ghost() {
    bool tesselates = _world.ClientTesselates;
    _world.ClientTesselates = true;
    var found = new List<string>();
    var fits = new Dictionary<string, int>();
    IBlockAccessor blocks = _world.World.BlockAccessor;
    var items = _world
      .World.Items.Where(i =>
        i?.Code != null
        && (
          PulleyItemDefinitions.TryRead(new ItemStack(i), out _, out _)
          || LineGearItemDefinitions.TryRead(new ItemStack(i), out _, out _)
          || BlockCastIronBevel.IsBevelGearItem(new ItemStack(i))
        )
      )
      .ToList();
    BlockPos rock = shared.Cell(8).AddCopy(4, 4, 4);
    BlockPos at = rock;

    void Judge(
      string kind,
      string what,
      HashSet<string> ghost,
      Func<string?> fit
    ) {
      HashSet<string> before = Drawn(at);
      if (fit() is { } refused) {
        found.Add($"{what}: refused {refused}");
        return;
      }
      fits[kind] = fits.GetValueOrDefault(kind) + 1;
      if (Differs(what, ghost, before, Drawn(at), Hanger(at)) is { } differs)
        found.Add(differs);
    }

    try {
      foreach (Block piece in Pieces()) {
        if (piece is BlockPipe pipe)
          foreach (
            BlockFacing face in BlockFacing.ALLFACES.Where(pipe.HasConnectorAt)
          ) {
            if (
              HandAssemblySpec.Of(piece)?.Cap == null
              || ((ICapOverlayMesh)pipe).CapOverlay(_world.ClientApi, face)
                is not { } cap
            )
              continue;
            if (Laid(piece, rock, face) is not { } pipeAt) {
              found.Add($"{piece.Code}: no click laid it");
              continue;
            }
            at = pipeAt;
            Judge(
              "cap",
              $"cap on {piece.Code} {face.Code}",
              Corners([cap]),
              () => {
                HandAssemblySpec spec = HandAssemblySpec.Of(piece)!;
                Item held = _world.World.Items.First(i =>
                  i?.Code != null
                  && WildcardUtil.Match(new AssetLocation(spec.Cap!), i.Code)
                );
                AssemblyResult? refused = HandAssemblyServer.FitCap(
                  _world.World,
                  Player(at, new ItemStack(held), spec.Tool).Player,
                  new AssemblyCap {
                    X = at.X,
                    Y = at.Y,
                    Z = at.Z,
                    Dimension = at.dimension,
                    Face = face.Index,
                    CapCode = held.Code.ToString(),
                  }
                );
                if (refused != null)
                  return refused.Code;
                return null;
              }
            );
            blocks.SetBlock(0, at);
            blocks.SetBlock(0, rock);
          }
        if (
          piece is not BlockCastIronShaft shaft
          || !piece.Code.Path.StartsWith("mpenergy-shaft-main-")
        )
          continue;
        foreach (Item item in items) {
          BlockFacing[] ends = BlockFacing.ALLFACES;
          bool bevel = BlockCastIronBevel.IsBevelGearItem(new ItemStack(item));
          foreach (BlockFacing end in bevel ? ends : [BlockFacing.NORTH]) {
            // One wall on a face that is neither an end of the shaft nor the gear's.
            BlockFacing side = BlockFacing.ALLFACES.First(f =>
              !shaft.HasConnectorAt(f) && f.Axis != end.Axis
            );
            // A line gear stands half a tooth further on every other cell across its shaft.
            foreach (
              BlockPos stand in bevel
                ? [rock]
                : new[] { rock, rock.AddCopy(side) }
            ) {
              // A pulley or a line gear leaves its cell no support: the shafts either side of it are carried instead.
              BlockPos[] walls = bevel
                ? []
                :
                [
                  .. BlockFacing
                    .ALLFACES.Where(shaft.HasConnectorAt)
                    .Select(f => stand.AddCopy(f)),
                ];
              foreach (BlockPos wall in walls)
                if (Laid(piece, wall, side.Opposite) == null)
                  found.Add($"{piece.Code}: no click laid it on the line");
              if (Laid(piece, stand, side.Opposite) is not { } shaftAt) {
                found.Add($"{piece.Code}: no click laid it");
                continue;
              }
              at = shaftAt;
              // The next step of the run draws the keys the laid joints hold.
              (
                (BlockEntityCastIronShaft)blocks.GetBlockEntity(at)
              ).OnNetworkUpdate(null);
              if (walls.Length > 0)
                blocks.SetBlock(0, stand);
              var slot = new DummySlot(new ItemStack(item));
              TestPlayer player = Player(at, slot.Itemstack, null);
              string code = "";
              string what = $"{item.Code} on {piece.Code} {end.Code}";
              if (bevel) {
                // The second gear takes a branch, which a shaft across the run has to reach first.
                BlockFacing branch = shaft.HasConnectorAt(end)
                  ? side.Opposite
                  : end;
                Block across = Pieces()
                  .First(b =>
                    b is BlockCastIronShaft s
                    && b.Code.Path.StartsWith("mpenergy-shaft-main-")
                    && s.HasConnectorAt(branch)
                  );
                for (int gear = 0; gear < 2; gear++) {
                  if (gear == 1)
                    blocks.SetBlock(across.Id, at.AddCopy(branch));
                  var target = (IHandFitCellTarget)blocks.GetBlock(at);
                  var point = new HandFitPoint(
                    at.Copy(),
                    Aim(at, gear == 0 ? end : branch).HitPosition
                  );
                  if (
                    target.Plan(
                      blocks,
                      at,
                      point,
                      slot.Itemstack,
                      out string? no
                    )
                      is not { } plan
                    || no != null
                  ) {
                    found.Add($"{what}: gear {gear + 1} refused {no}");
                    break;
                  }
                  Judge(
                    gear == 0 ? "bevel" : "second bevel",
                    what,
                    Fitted(
                      target.Ghost(
                        _world.ClientApi,
                        at,
                        point,
                        slot.Itemstack,
                        plan
                      )
                    ),
                    () =>
                      target.Fit(
                        _world.World,
                        at,
                        point,
                        player.Player,
                        slot,
                        ref code
                      )
                        ? null
                        : code
                  );
                }
              } else if (
                  shaft.FitResult(blocks, at, slot.Itemstack, out _) is { } made
                )
                Judge(
                  PulleyItemDefinitions.TryRead(slot.Itemstack, out _, out _)
                    ? "pulley"
                    : "line gear",
                  what,
                  Fitted(
                    ((IHandFitTarget)shaft).FitGhost(_world.ClientApi, at, made)
                  ),
                  () =>
                    shaft.Fit(_world.World, at, player.Player, slot, ref code)
                      ? null
                      : code
                );
              foreach (BlockFacing face in BlockFacing.ALLFACES)
                blocks.SetBlock(0, at.AddCopy(face));
              blocks.SetBlock(0, at);
              foreach (BlockPos wall in walls) {
                blocks.SetBlock(0, wall.AddCopy(side.Opposite));
                blocks.SetBlock(0, wall);
              }
            }
          }
        }
      }
    } finally {
      _world.ClientTesselates = tesselates;
      shared.ReleaseLast();
    }

    foreach (
      string kind in new[]
      {
        "cap",
        "pulley",
        "line gear",
        "bevel",
        "second bevel",
      }
    )
      Premise.NotEmpty(Enumerable.Range(0, fits.GetValueOrDefault(kind)), kind);
    Assert.True(found.Count == 0, string.Join(" | ", found));
  }
}
