using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Machines.BellyHelve;

/// <summary>The shingling chain's shared numbers: a puddled ball lies on the belly helve's pad or a vanilla anvil as a
/// loose lump of metal voxels in a slag crust, and a helve beats it down into a bloom; a bloom pile lies
/// there as its bare blooms, and the helve welds two into an ingot or a rod, as they are laid, or flattens four
/// into a plate. Mass is conserved exactly; nothing is shed.</summary>
public static class Shingling {
  /// <summary>The work item a ball or a bloom pile becomes on an anvil. Its own item, not vanilla's <c>workitem-iron</c>:
  /// the helve needs exactly one matching recipe, and iron has dozens.</summary>
  public const string WorkItemCode = "iiex:shingleworkitem-iron";

  /// <summary>The bloom's smithing recipe code.</summary>
  public const string RecipeCode = "iiexshingle";

  /// <summary>Metal voxels one ball is worth, at the density the pig already uses (2.5 u per voxel). The
  /// bloom is exactly this many.</summary>
  public const int BallVoxels = 20;

  /// <summary>Steps the belly helve lands in one blow; a step moves or clears one voxel.</summary>
  public const int StepsPerBlow = 2;

  /// <summary>Balls the pad takes at once; one ball shingles to one bloom.</summary>
  public const int BallsPerPad = 1;

  /// <summary>Voxels across the anvil the bloom occupies, x <see cref="OriginX"/>..<see cref="OriginX"/>+<see cref="Width"/>-1.</summary>
  public const int Width = 2;

  /// <summary>Voxels deep the bloom occupies, z <see cref="OriginZ"/>..<see cref="OriginZ"/>+<see cref="Depth"/>-1.</summary>
  public const int Depth = 5;

  /// <summary>Layers the bloom stands, y 0..<see cref="Layers"/>-1.</summary>
  public const int Layers = 2;

  /// <summary>Anvil voxel the bloom's narrow axis starts at: (16 - <see cref="Width"/>) / 2, where the
  /// centred smithing pattern lands.</summary>
  public const int OriginX = (16 - Width) / 2;

  /// <summary>Anvil voxel the bloom's long axis starts at: (16 - <see cref="Depth"/>) / 2, where the
  /// centred smithing pattern lands.</summary>
  public const int OriginZ = (16 - Depth) / 2;

  /// <summary>Slag voxels laid around a ball's metal.</summary>
  public const int CrustVoxels = 10;

  /// <summary>The bloom one ball shingles to.</summary>
  public const string BloomCode = "iiex:stock-bloom";

  /// <summary>The pile of two blooms joined side by side, laid on the pad whole and welded to an ingot.</summary>
  public const string BloomPile2Code = "iiex:stock-bloompile2";

  /// <summary>The pile of two blooms joined end to end, laid on the pad whole and welded to a rod.</summary>
  public const string BloomPileRodCode = "iiex:stock-bloompilerod";

  /// <summary>The pile of four blooms joined two on two, laid on the pad whole and flattened to a plate.</summary>
  public const string BloomPile4Code = "iiex:stock-bloompile4";

  /// <summary>The in-game error a lone bloom offered to a pad raises; its text is the lang key
  /// <c>game:ingameerror-</c> plus this.</summary>
  public const string LoneBloomCode = "iiex-pad-lonebloom";

  /// <summary>The in-game error a ball or bloom pile under working heat raises, on the pad and on a vanilla anvil; its
  /// text takes the piece's heat and the heat it needs, in degrees Celsius.</summary>
  public const string ColdCode = "iiex-pad-cold";

  /// <summary>The in-game error a piece offered to a pad that already holds work raises.</summary>
  public const string PadFullCode = "iiex-pad-full";

  /// <summary>Blooms in the bloom pile <paramref name="code"/> names: <see cref="BloomsPerIngot"/>,
  /// <see cref="BloomsPerRod"/> or <see cref="BloomsPerPlate"/>; 0 for any other code, a lone bloom and null included.</summary>
  public static int BloomsIn(string? code) =>
    code switch {
      BloomPile2Code => BloomsPerIngot,
      BloomPileRodCode => BloomsPerRod,
      BloomPile4Code => BloomsPerPlate,
      _ => 0,
    };

  /// <summary>The bloom pile a count alone names, for a pad saved without its pile's code:
  /// <see cref="BloomPile4Code"/> for <see cref="BloomsPerPlate"/>, otherwise <see cref="BloomPile2Code"/>.</summary>
  public static string BloomPileCode(int blooms) =>
    blooms == BloomsPerPlate ? BloomPile4Code : BloomPile2Code;

  /// <summary>Blooms in one ingot.</summary>
  public const int BloomsPerIngot = 2;

  /// <summary>Blooms in one rod.</summary>
  public const int BloomsPerRod = 2;

  /// <summary>Blooms in one plate.</summary>
  public const int BloomsPerPlate = 4;

  /// <summary>The ingot two blooms weld to.</summary>
  public const string IngotCode = "game:ingot-iron";

  /// <summary>The rod two blooms weld to.</summary>
  public const string RodCode = "game:rod-iron";

  /// <summary>The plate four blooms flatten to.</summary>
  public const string PlateCode = "game:metalplate-iron";

  /// <summary>Units of metal in the welded ingot, vanilla's own.</summary>
  public const int IngotUnits = 100;

  /// <summary>Units of metal in the welded rod, vanilla's own.</summary>
  public const int RodUnits = 100;

  /// <summary>Units of metal in the flattened plate, vanilla's own.</summary>
  public const int PlateUnits = 200;

  /// <summary>The ingot's smithing recipe code.</summary>
  public const string IngotRecipeCode = "iiexshingleingot";

  /// <summary>The rod's smithing recipe code.</summary>
  public const string RodRecipeCode = "iiexshinglerod";

  /// <summary>The plate's smithing recipe code.</summary>
  public const string PlateRecipeCode = "iiexshingleplate";

  /// <summary>The work item's attribute that names the bloom pile it was laid from; a laid ball's has none.</summary>
  public const string PileKey = "bloomPile";

  /// <summary>Where each bloom of a laid ingot or plate pile starts, (x, y, z), in order: <see cref="Width"/> x
  /// <see cref="Layers"/> x <see cref="Depth"/> voxels under the head's face, two either side of the ingot box
  /// and two stacked on them.</summary>
  public static readonly ImmutableArray<(int X, int Y, int Z)> BloomSlots =
  [
    (4, 0, 5),
    (10, 0, 5),
    (4, 2, 5),
    (10, 2, 5),
  ];

  /// <summary>Where each bloom of a laid rod pile starts, (x, y, z): the two lapped in line, one each side of the
  /// rod's box and clear of it.</summary>
  public static readonly ImmutableArray<(int X, int Y, int Z)> RodSlots =
  [
    (5, 0, 3),
    (9, 0, 8),
  ];

  /// <summary>The box of anvil voxels a form fills: x from <paramref name="X"/>, z from
  /// <paramref name="Z"/>, y from 0. Every field counts anvil voxels; <paramref name="Width"/> runs along x,
  /// <paramref name="Depth"/> along z and <paramref name="Layers"/> along y.</summary>
  public readonly record struct FormBox(
    int X,
    int Z,
    int Width,
    int Depth,
    int Layers
  ) {
    /// <summary>Metal voxels the form holds when full.</summary>
    public int Voxels => Width * Depth * Layers;

    /// <summary>Whether the anvil voxel lies in the box.</summary>
    public bool Contains(int x, int y, int z) =>
      y < Layers && x >= X && x < X + Width && z >= Z && z < Z + Depth;

    /// <summary>A box centred on the 16-voxel grid, where the centred smithing pattern lands.</summary>
    public static FormBox Centred(int width, int depth, int layers) =>
      new((16 - width) / 2, (16 - depth) / 2, width, depth, layers);
  }

  /// <summary>The bloom's box: one ball's 20 voxels.</summary>
  public static readonly FormBox BloomBox = new(
    OriginX,
    OriginZ,
    Width,
    Depth,
    Layers
  );

  /// <summary>The ingot's box, 4 x 5 x 2: two blooms side by side, 40 voxels.</summary>
  public static readonly FormBox IngotBox = FormBox.Centred(4, 5, 2);

  /// <summary>The rod's box, 2 x 10 x 2: two blooms end to end, 40 voxels.</summary>
  public static readonly FormBox RodBox = FormBox.Centred(2, 10, 2);

  /// <summary>The plate's box, 10 x 8 x 1: four blooms flattened, 80 voxels.</summary>
  public static readonly FormBox PlateBox = FormBox.Centred(10, 8, 1);

  /// <summary>The in-game error a hand hammer's stroke on a laid ball or bloom pile raises; its text is the lang key
  /// <c>game:ingameerror-</c> plus this.</summary>
  public const string HandRefusedCode = "iiex-shingle-hand";

  /// <summary>Anvil tier a ball or a bloom pile needs to be laid, as vanilla's iron bloom needs: 2, a bronze anvil or better.</summary>
  public const int AnvilTier = 2;

  /// <summary>Voxels of the envelope a laid ball spreads in, along x.</summary>
  public const int EnvelopeX = 6;

  /// <summary>Voxels of the envelope a laid ball spreads in, along y.</summary>
  public const int EnvelopeY = 4;

  /// <summary>Voxels of the envelope a laid ball spreads in, along z.</summary>
  public const int EnvelopeZ = 4;

  /// <summary>First anvil voxel of the envelope along x; the envelope is centred under the head's face.</summary>
  public const int EnvelopeMinX = (16 - EnvelopeX) / 2;

  /// <summary>First anvil voxel of the envelope along z; the envelope is centred under the head's face.</summary>
  public const int EnvelopeMinZ = (16 - EnvelopeZ) / 2;

  /// <summary>The drawn lump of <c>shapes/item/puddled-ironball.json</c> as boxes in anvil voxels, (x1, y1, z1, x2, y2,
  /// z2, slag) in the shape's element order, slag for every element but <c>Lump</c>, <c>LumpBody</c> and <c>LumpNobS</c>.
  /// Rotations are not applied.</summary>
  public static readonly ImmutableArray<(
    float X1,
    float Y1,
    float Z1,
    float X2,
    float Y2,
    float Z2,
    bool Slag
  )> LumpBoxes =
  [
    (5.6923f, 0f, 6.6389f, 9.3923f, 1.1471f, 9.3611f, false),
    (6.9423f, 0.9559f, 6.8333f, 9.9231f, 2.2941f, 9.1667f, false),
    (6.6538f, 2.1029f, 7.2222f, 9.1538f, 2.8676f, 8.7778f, true),
    (7.2308f, 2.6765f, 7.6111f, 8.1923f, 3.25f, 8.3889f, true),
    (5.5f, 0.1912f, 7.2222f, 6.2692f, 1.3382f, 8.3889f, true),
    (9.7308f, 0.5735f, 8f, 10.5f, 1.7206f, 8.9722f, true),
    (6.8461f, 0.3824f, 6.25f, 8.1923f, 1.5294f, 7.0278f, true),
    (8.3846f, 0.7647f, 8.9722f, 9.5385f, 1.9118f, 9.75f, false),
    (5.8846f, 0.9559f, 8.9722f, 6.8461f, 1.7206f, 9.5556f, true),
    (9.1538f, 1.9118f, 7.0278f, 10.1154f, 2.4853f, 7.8056f, true),
    (9.3923f, 0f, 6.6389f, 10.3077f, 1.1471f, 9.3611f, true),
    (6.0769f, 0.9559f, 6.8333f, 6.9423f, 2.2941f, 9.1667f, true),
  ];

  /// <summary>Lays a puddled ball on <paramref name="voxels"/> as the drawn lump (<see cref="LumpBoxes"/>). Mutates the
  /// grid and expects an empty 16 x 6 x 16 one.</summary>
  /// <remarks>The <see cref="BallVoxels"/> metal cells are the lowest, most central and fullest a metal box reaches into,
  /// each on layer 0 or a metal cell; the <see cref="CrustVoxels"/> slag cells the highest and fullest a slag box reaches
  /// into, each touching a laid cell; ranks carry a jitter from <paramref name="rand"/>. All cells lie inside the envelope (<see cref="EnvelopeMinX"/>, <see cref="EnvelopeMinZ"/>, sizes
  /// <see cref="EnvelopeX"/> x <see cref="EnvelopeY"/> x <see cref="EnvelopeZ"/>).</remarks>
  /// <param name="voxels">The anvil's voxel grid, 16 x 6 x 16.</param>
  /// <param name="rand">The random source the jitter comes from, the world's.</param>
  public static void LayBall(byte[,,] voxels, Random rand) {
    // The share of each cell that the fullest box of a kind fills.
    var metal = new Dictionary<(int X, int Y, int Z), float>();
    var slag = new Dictionary<(int X, int Y, int Z), float>();
    for (int x = 0; x < voxels.GetLength(0); x++)
      for (int y = 0; y < voxels.GetLength(1); y++)
        for (int z = 0; z < voxels.GetLength(2); z++)
          foreach (var box in LumpBoxes) {
            float share =
              Overlap(x, box.X1, box.X2)
              * Overlap(y, box.Y1, box.Y2)
              * Overlap(z, box.Z1, box.Z2);
            var kind = box.Slag ? slag : metal;
            if (share > kind.GetValueOrDefault((x, y, z)))
              kind[(x, y, z)] = share;
          }

    const float centreX = 8f;
    const float centreZ = 8f;
    var laid = new HashSet<(int X, int Y, int Z)>();
    var metalRank = metal.ToDictionary(
      c => c.Key,
      c => {
        float dx = c.Key.X + 0.5f - centreX;
        float dz = c.Key.Z + 0.5f - centreZ;
        return MathF.Sqrt(dx * dx + dz * dz) / 3f
          + c.Key.Y * 0.2f
          + (1f - c.Value)
          + (float)rand.NextDouble() * 0.5f;
      }
    );
    while (laid.Count < BallVoxels) {
      var next = metalRank
        .Where(c => !laid.Contains(c.Key) && Rests(laid, c.Key))
        .OrderBy(c => c.Value)
        .Select(c => ((int X, int Y, int Z)?)c.Key)
        .FirstOrDefault();
      if (next is not { } cell)
        break;
      laid.Add(cell);
    }
    var slagRank = slag.ToDictionary(
      c => c.Key,
      c => -c.Key.Y + (1f - c.Value) + (float)rand.NextDouble() * 0.5f
    );
    var crust = new HashSet<(int X, int Y, int Z)>();
    while (crust.Count < CrustVoxels) {
      var next = slagRank
        .Where(c =>
          !laid.Contains(c.Key)
          && !crust.Contains(c.Key)
          && (Touches(laid, c.Key) || Touches(crust, c.Key))
        )
        .OrderBy(c => c.Value)
        .Select(c => ((int X, int Y, int Z)?)c.Key)
        .FirstOrDefault();
      if (next is not { } cell)
        break;
      crust.Add(cell);
    }
    foreach (var c in crust)
      voxels[c.X, c.Y, c.Z] = (byte)EnumVoxelMaterial.Slag;
    foreach (var c in laid)
      voxels[c.X, c.Y, c.Z] = (byte)EnumVoxelMaterial.Metal;
  }

  // The length of voxel [cell, cell + 1] lying inside [from, to].
  private static float Overlap(int cell, float from, float to) =>
    MathF.Max(0f, MathF.Min(cell + 1, to) - MathF.Max(cell, from));

  private static bool Rests(
    HashSet<(int X, int Y, int Z)> laid,
    (int X, int Y, int Z) c
  ) => c.Y == 0 || laid.Contains((c.X, c.Y - 1, c.Z));

  private static bool Touches(
    HashSet<(int X, int Y, int Z)> laid,
    (int X, int Y, int Z) c
  ) =>
    laid.Contains((c.X - 1, c.Y, c.Z))
    || laid.Contains((c.X + 1, c.Y, c.Z))
    || laid.Contains((c.X, c.Y - 1, c.Z))
    || laid.Contains((c.X, c.Y + 1, c.Z))
    || laid.Contains((c.X, c.Y, c.Z - 1))
    || laid.Contains((c.X, c.Y, c.Z + 1));

  /// <summary>Whether every voxel of <paramref name="voxels"/> is joined by faces to a voxel of layer 0 through
  /// voxels of any material. An empty grid is joined.</summary>
  /// <param name="voxels">The anvil's voxel grid, 16 x 6 x 16.</param>
  public static bool AllJoinedToBase(byte[,,] voxels) {
    int sx = voxels.GetLength(0);
    int sy = voxels.GetLength(1);
    int sz = voxels.GetLength(2);
    var seen = new bool[sx, sy, sz];
    var open = new Stack<(int X, int Y, int Z)>();
    int lit = 0;
    foreach (byte v in voxels)
      if (v != 0)
        lit++;
    for (int x = 0; x < sx; x++)
      for (int z = 0; z < sz; z++)
        if (voxels[x, 0, z] != 0) {
          seen[x, 0, z] = true;
          open.Push((x, 0, z));
        }
    int reached = open.Count;
    while (open.Count > 0) {
      var (cx, cy, cz) = open.Pop();
      for (int d = 0; d < 6; d++) {
        int x =
          cx
          + (
            d == 0 ? 1
            : d == 1 ? -1
            : 0
          );
        int y =
          cy
          + (
            d == 2 ? 1
            : d == 3 ? -1
            : 0
          );
        int z =
          cz
          + (
            d == 4 ? 1
            : d == 5 ? -1
            : 0
          );
        if (
          x < 0
          || y < 0
          || z < 0
          || x >= sx
          || y >= sy
          || z >= sz
          || seen[x, y, z]
          || voxels[x, y, z] == 0
        )
          continue;
        seen[x, y, z] = true;
        reached++;
        open.Push((x, y, z));
      }
    }
    return reached == lit;
  }

  /// <summary>Lays the blooms of the pile <paramref name="pile"/> on <paramref name="voxels"/> as bare metal, each
  /// <see cref="Width"/> x <see cref="Layers"/> x <see cref="Depth"/>, at <see cref="RodSlots"/> for the rod pile and
  /// <see cref="BloomSlots"/> for the others. Mutates the grid and expects an empty 16 x 6 x 16 one; lays nothing
  /// for a code that is no bloom pile.</summary>
  /// <param name="voxels">The anvil's voxel grid, 16 x 6 x 16.</param>
  /// <param name="pile">The pile's full item code.</param>
  public static void LayPile(byte[,,] voxels, string? pile) {
    ImmutableArray<(int X, int Y, int Z)> slots =
      pile == BloomPileRodCode ? RodSlots : BloomSlots;
    for (int bloom = 0; bloom < BloomsIn(pile); bloom++)
      for (int x = 0; x < Width; x++)
        for (int y = 0; y < Layers; y++)
          for (int z = 0; z < Depth; z++)
            voxels[slots[bloom].X + x, slots[bloom].Y + y, slots[bloom].Z + z] =
              (byte)EnumVoxelMaterial.Metal;
  }

  /// <summary>Whether <paramref name="stack"/> is hot enough to lay and work: at half its melting point or over, the rule
  /// vanilla's ingots follow.</summary>
  /// <param name="world">The world the temperature and melting point are read in.</param>
  /// <param name="stack">A ball or a bloom pile.</param>
  public static bool IsWorkable(IWorldAccessor world, ItemStack stack) =>
    stack.Collectible.GetTemperature(world, stack) >= HeatNeeded(world, stack);

  /// <summary>The heat at which <paramref name="stack"/> can be laid and worked: half its melting point.</summary>
  /// <param name="world">The world the melting point is read in.</param>
  /// <param name="stack">A ball or a bloom pile.</param>
  /// <returns>Degrees Celsius.</returns>
  public static float HeatNeeded(IWorldAccessor world, ItemStack stack) =>
    StockHeat.MeltingPoint(world, stack) / 2f;

  /// <summary>The arguments of <see cref="ColdCode"/>'s text for a piece under working heat.</summary>
  /// <param name="world">The world the heat is read in.</param>
  /// <param name="stack">A ball or a bloom pile.</param>
  /// <returns>Its heat, rounded down, and the heat it needs, rounded up, in degrees Celsius.</returns>
  public static object[] ColdArgs(IWorldAccessor world, ItemStack stack) =>
    [
      (int)Math.Floor(stack.Collectible.GetTemperature(world, stack)),
      (int)Math.Ceiling(HeatNeeded(world, stack)),
    ];

  /// <summary>Raises <see cref="ColdCode"/> on the client that put a cold piece on a vanilla anvil. Does nothing on a
  /// server, where the placement has no player to tell.</summary>
  /// <param name="anvil">The anvil the piece was offered to.</param>
  /// <param name="stack">The ball or bloom pile offered.</param>
  public static void RefuseCold(BlockEntityAnvil anvil, ItemStack stack) {
    if (anvil.Api is ICoreClientAPI capi)
      capi.TriggerIngameError(
        anvil,
        ColdCode,
        Lang.Get($"game:ingameerror-{ColdCode}", ColdArgs(capi.World, stack))
      );
  }

  /// <summary>Raises <see cref="HandRefusedCode"/> for the hand hammer: to <paramref name="player"/> when it is
  /// a server player, otherwise on the client that struck. Does nothing on a server with no server player.</summary>
  /// <param name="api">The side the refusal runs on.</param>
  /// <param name="anvil">The anvil the hammer struck.</param>
  /// <param name="player">The player who struck, or null when only the client's own error applies.</param>
  public static void RefuseHand(
    ICoreAPI api,
    BlockEntityAnvil anvil,
    IPlayer? player
  ) {
    if (player is IServerPlayer server)
      server.SendIngameError(HandRefusedCode);
    else if (api is ICoreClientAPI capi)
      capi.TriggerIngameError(
        anvil,
        HandRefusedCode,
        Lang.Get($"game:ingameerror-{HandRefusedCode}")
      );
  }

  /// <summary>The helve mode of a pile: <see cref="EnumHelveWorkableMode.TestSufficientVoxelsWorkable"/>, which
  /// moves metal and never makes or destroys it, while any metal lies on the anvil, otherwise
  /// <see cref="EnumHelveWorkableMode.NotWorkable"/>.</summary>
  /// <param name="voxels">The anvil's voxel grid, or null for an empty anvil.</param>
  public static EnumHelveWorkableMode HelveMode(byte[,,]? voxels) {
    if (voxels != null)
      foreach (byte voxel in voxels)
        if (voxel == (byte)EnumVoxelMaterial.Metal)
          return EnumHelveWorkableMode.TestSufficientVoxelsWorkable;
    return EnumHelveWorkableMode.NotWorkable;
  }
}
