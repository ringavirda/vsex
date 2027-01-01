using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.SmokeStack;

/// <summary>A lit fire a smoke stack was worked out with.</summary>
/// <param name="Kind">What burns there.</param>
/// <param name="Cell">The cell of its opening.</param>
/// <param name="Face">The side of <paramref name="Cell"/> the opening is on.</param>
/// <param name="Share">The share of its full draught it gets, 0 to 1.</param>
/// <param name="Run">Which of the chimney's openings its run ends at, by index.</param>
/// <param name="Stopped">Whether no air comes in through it, so it draws nothing of its share.</param>
internal readonly record struct StackFire(
  FlueOpeningKind Kind,
  BlockPos Cell,
  BlockFacing Face,
  float Share,
  int Run,
  bool Stopped = false
) {
  /// <summary>Whether it gets a draught and takes air by it.</summary>
  public bool Draws => Share > 0f && !Stopped;
}

// An open end of the flues: the flue block's cell, or the intake's when nothing stands before it, the index of its run and the
// side of the chimney the run ends at. Block is as in FlueEnd, counted from the chimney.
internal readonly record struct StackEnd(
  BlockPos Cell,
  BlockFacing Face,
  int Run,
  BlockFacing Side,
  int Block
) {
  /// <summary>Whether it is on a flue, which then draws nothing; else it is cold air into the chimney itself.</summary>
  public bool OnFlue => Block > 0;
}

/// <summary>What a smoke stack gives each fire its flues join, as worked out at one moment.</summary>
public sealed class SmokeStackDraught {
  /// <summary>Lit forges one run carries; one more and none of them draws.</summary>
  public const int MostForgesOnRun = 3;

  /// <summary>Lit forges one stack carries; one more and none of them draws.</summary>
  public const int MostForges = 6;

  /// <summary>Coal in kg an hour a boiler burns at full fire.</summary>
  public const float BoilerFullFireKgPerHour = 134f;

  // Pa at a hollow fire that gives its full draught.
  private const float FullHeadPa = 55f;

  // In m over the shaft's courses: from a hollow fire's coke, and from the inlets, to the top.
  private const float FireUnderShaftM = 2f;
  private const float InletsUnderShaftM = 1.75f;

  // In C, the change of the outside air that asks for a new reckoning.
  private const float AirStepC = 2f;

  private const float BoreSideM = 1f;
  private const float FlueSideM = 11f / 16f;

  // In velocity heads.
  private const float TurnHeads = 1f;
  private const float HoodHeads = 3.6f;
  private const float OpenEndHeads = 2.5f;

  private const float BoilerFlueM = 24f;
  private const float FireKgPerSecond = 0.55f;

  // The gas of a forge is mostly air.
  private const float ForgeGasDensityRatio = 1f;

  private readonly FlueRun[] _runs;

  // Null until the first tick after it was read back.
  private float? _airC;

  // Whether the shares are those read back, with a part of the flues never loaded since.
  private bool _asSaved;

  // The fires read back that no run has met since, with the shares they were saved with.
  private StackFire[] _beyond = [];

  // The open ends read back that lie past the loaded part of their run, as far as is known.
  private StackEnd[] _endsBeyond = [];
  private readonly List<StackEnd> _ends = [];
  private readonly List<StackFire> _fires = [];
  private readonly List<float> _flows = [];
  private readonly List<BlockFacing> _crowdedSides = [];

  private SmokeStackDraught(int courses, FlueRun[] runs) {
    Courses = courses;
    _runs = runs;
  }

  /// <summary>The shaft courses it was worked out for.</summary>
  public int Courses { get; }

  /// <summary>Heat of the mixed gas in the bore, in C; the outside air's when nothing is joined.</summary>
  public float GasHeat { get; private set; }

  /// <summary>The share of its full draught the fire behind an opening gets.</summary>
  /// <param name="cell">The cell of the boiler's, the hood's or the hollow fire's opening.</param>
  /// <param name="face">The side of <paramref name="cell"/> the opening is on.</param>
  /// <returns>0 to 1; of a hood 1 when it draws and 0 when not. 0 for a fire that is out, is on a run with an open end or does not reach this stack.</returns>
  public float ShareAt(BlockPos cell, BlockFacing face) {
    int at = IndexOf(cell, face);
    return at < 0 ? 0f : _fires[at].Share;
  }

  /// <summary>Gas in kg a second the flues would take from the fire behind an opening, whether it draws or spills; 0 for a
  /// fire that is out, and on a client.</summary>
  /// <param name="cell">The cell of the opening.</param>
  /// <param name="face">The side of <paramref name="cell"/> the opening is on.</param>
  internal float KgPerSecondAt(BlockPos cell, BlockFacing face) {
    int at = IndexOf(cell, face);
    return at < 0 || at >= _flows.Count ? 0f : _flows[at];
  }

  private int IndexOf(BlockPos cell, BlockFacing face) =>
    _fires.FindIndex(f => f.Face == face && f.Cell.Equals(cell));

  /// <summary>The lit fires joined by a run without an open end, those that get no draught too.</summary>
  internal IReadOnlyList<StackFire> Fires => _fires;

  /// <summary>Whether a fire is joined, lit or not.</summary>
  internal bool HasJoined { get; private set; }

  /// <summary>Whether nothing closes the front and no flue stands there.</summary>
  internal bool IsFrontOpen { get; private set; }

  /// <summary>Whether more forges are lit than the stack carries.</summary>
  internal bool IsCrowded { get; private set; }

  /// <summary>The nearest open end of the flues on each side that has one.</summary>
  internal IReadOnlyList<StackEnd> OpenFlues =>
    [
      .. _ends
        .Where(e => e.OnFlue)
        .GroupBy(e => e.Side)
        .Select(side => side.MinBy(e => e.Block)),
    ];

  /// <summary>The sides whose flues have an open end, each once.</summary>
  internal IReadOnlyList<BlockFacing> OpenSides =>
    OpenFlues.Select(e => e.Side).ToList();

  /// <summary>The sides with more lit forges on a run than it carries, each once.</summary>
  internal IReadOnlyList<BlockFacing> CrowdedSides => _crowdedSides;

  /// <summary>The shares of all its fires together; 0 when none draws.</summary>
  internal float Pull => _fires.Sum(f => f.Share);

  /// <summary>Whether smoke comes up the stack: a fire draws, or a hollow fire is lit, which smokes up its flue without a
  /// draught too.</summary>
  internal bool Smokes =>
    _fires.Exists(f => f.Share > 0f || f.Kind == FlueOpeningKind.Fire);

  #region Saved form

  /// <summary>Writes what <see cref="Read"/> restores, cells as offsets from <paramref name="origin"/>.</summary>
  internal TreeAttribute Written(BlockPos origin) {
    var tree = new TreeAttribute();
    tree.SetInt("courses", Courses);
    tree.SetFloat("gasHeat", GasHeat);
    tree.SetBool("joined", HasJoined);
    tree.SetBool("frontOpen", IsFrontOpen);
    tree.SetBool("crowded", IsCrowded);
    tree.SetString("crowdedSides", Letters(_crowdedSides));
    tree.SetInt("fires", _fires.Count);
    for (int i = 0; i < _fires.Count; i++) {
      StackFire fire = _fires[i];
      var one = new TreeAttribute();
      one.SetInt("kind", (int)fire.Kind);
      SavedOffset.Write(one, "cell", origin, fire.Cell);
      one.SetString("face", Letters([fire.Face]));
      one.SetFloat("share", fire.Share);
      one.SetInt("run", fire.Run);
      if (fire.Stopped)
        one.SetBool("stopped", true);
      tree["fire" + i] = one;
    }
    tree.SetInt("ends", _ends.Count);
    for (int i = 0; i < _ends.Count; i++) {
      var one = new TreeAttribute();
      SavedOffset.Write(one, "cell", origin, _ends[i].Cell);
      one.SetString("face", Letters([_ends[i].Face]));
      one.SetInt("run", _ends[i].Run);
      one.SetString("side", Letters([_ends[i].Side]));
      one.SetInt("block", _ends[i].Block);
      tree["end" + i] = one;
    }
    return tree;
  }

  /// <summary>Restores a written draught. It holds no flues, so <see cref="Stands"/> is false and the next tick follows them;
  /// its shares stay until all of them have been loaded or something changes.</summary>
  internal static SmokeStackDraught Read(ITreeAttribute tree, BlockPos origin) {
    var draught = new SmokeStackDraught(tree.GetInt("courses"), []) {
      _asSaved = true,
      GasHeat = tree.GetFloat("gasHeat"),
      HasJoined = tree.GetBool("joined"),
      IsFrontOpen = tree.GetBool("frontOpen"),
      IsCrowded = tree.GetBool("crowded"),
    };
    draught._crowdedSides.AddRange(Sides(tree.GetString("crowdedSides")));
    for (int i = 0; i < tree.GetInt("fires"); i++)
      if (
        tree["fire" + i] is ITreeAttribute one
        && SavedOffset.Read(one, "cell", origin) is { } cell
      )
        draught._fires.Add(
          new StackFire(
            (FlueOpeningKind)one.GetInt("kind"),
            cell,
            BlockFacing.FromFirstLetter(one.GetString("face")),
            one.GetFloat("share"),
            one.GetInt("run"),
            one.GetBool("stopped")
          )
        );
    for (int i = 0; i < tree.GetInt("ends"); i++)
      if (
        tree["end" + i] is ITreeAttribute one
        && SavedOffset.Read(one, "cell", origin) is { } cell
        && one.GetString("side") is { } side
      )
        draught._ends.Add(
          new StackEnd(
            cell,
            BlockFacing.FromFirstLetter(one.GetString("face")),
            one.GetInt("run"),
            BlockFacing.FromFirstLetter(side),
            one.GetInt("block")
          )
        );
    draught._beyond = [.. draught._fires];
    draught._endsBeyond = [.. draught._ends];
    return draught;
  }

  private static string Letters(IEnumerable<BlockFacing> sides) =>
    string.Concat(sides.Select(s => s.Code[0]));

  private static IEnumerable<BlockFacing> Sides(string? letters) =>
    (letters ?? "").Select(BlockFacing.FromFirstLetter);

  #endregion

  /// <summary>Whether <paramref name="other"/> gives every fire the same and has the same to tell.</summary>
  internal bool Gives(SmokeStackDraught? other) =>
    other != null
    && Courses == other.Courses
    && GasHeat == other.GasHeat
    && HasJoined == other.HasJoined
    && IsFrontOpen == other.IsFrontOpen
    && IsCrowded == other.IsCrowded
    && _crowdedSides.SequenceEqual(other._crowdedSides)
    && _fires.SequenceEqual(other._fires)
    && _ends.SequenceEqual(other._ends);

  /// <summary>Whether working it out again would give the same.</summary>
  /// <param name="courses">The shaft courses that count now.</param>
  /// <param name="airC">Heat of the outside air now, in C.</param>
  internal bool Stands(IBlockAccessor blocks, int courses, float airC) =>
    _runs.Length > 0
    && IsFor(courses, airC)
    && _runs.All(run => run.Stands(blocks));

  private bool IsFor(int courses, float airC) =>
    courses == Courses && Math.Abs(airC - (_airC ?? airC)) <= AirStepC;

  /// <summary>Follows the flues from each opening and shares the draught out.</summary>
  /// <param name="openings">The chimney's openings, lit, its front first.</param>
  /// <param name="courses">Shaft courses that count.</param>
  /// <param name="airC">Heat of the outside air, in C.</param>
  /// <param name="last">The result before, which what is not loaded is taken from.</param>
  internal static SmokeStackDraught From(
    IBlockAccessor blocks,
    FlueOpening[] openings,
    int courses,
    float airC,
    SmokeStackDraught? last
  ) {
    FlueRun[] runs =
    [
      .. openings.Select(
        (o, i) => FlueRun.From(blocks, o, last?._runs.ElementAtOrDefault(i))
      ),
    ];
    if (
      last is { _asSaved: true }
      && last.IsFor(courses, airC)
      && last._runs.All(run => run.IsUnchanged(blocks))
      && runs.Any(run => run.Unread.Count > 0)
    )
      return last.Following(runs, airC);
    var draught = new SmokeStackDraught(courses, runs) {
      _airC = airC,
      _beyond =
      [
        .. (last?._beyond ?? []).Where(f => IsBeyond(blocks, runs, f)),
      ],
      _endsBeyond =
      [
        .. (last?._endsBeyond ?? []).Where(e =>
          runs[e.Run].Unread.Count > 0
          && FlueRun.MayEndOpen(blocks, e.Cell, e.Face)
        ),
      ],
    };
    draught.Share(openings, airC);
    return draught;
  }

  // The same shares with the flues as far as they are loaded.
  private SmokeStackDraught Following(FlueRun[] runs, float airC) {
    var draught = new SmokeStackDraught(Courses, runs) {
      _airC = _airC ?? airC,
      _asSaved = true,
      _beyond = _beyond,
      _endsBeyond = _endsBeyond,
      GasHeat = GasHeat,
      HasJoined = HasJoined,
      IsFrontOpen = IsFrontOpen,
      IsCrowded = IsCrowded,
    };
    draught._fires.AddRange(_fires);
    draught._ends.AddRange(_ends);
    draught._crowdedSides.AddRange(_crowdedSides);
    return draught;
  }

  // Whether a fire read back may still be joined past the loaded part of its run.
  private static bool IsBeyond(
    IBlockAccessor blocks,
    FlueRun[] runs,
    StackFire fire
  ) =>
    runs[fire.Run].Unread.Count > 0
    && !runs.Any(run =>
      run.Inlets.Any(w => w.Face == fire.Face && w.Cell.Equals(fire.Cell))
    )
    && (
      !FlueOpenings.IsLoaded(blocks, fire.Cell)
      || FlueOpenings.At(blocks, fire.Cell, fire.Face) is { Lit: true }
    );

  private void Share(FlueOpening[] openings, float airC) {
    StackDraughtRates rates = BlockEntityFurnaceCore.DraughtRates;
    float fullBoiler = StackDraught.GasKgPerSecond(
      BoilerFullFireKgPerHour,
      rates
    );
    _ends.AddRange(
      _runs
        .SelectMany(
          (r, i) =>
            r.OpenEnds.Select(e => new StackEnd(
              e.Cell,
              e.Face,
              i,
              openings[i].Face,
              e.Block
            ))
        )
        .Concat(_endsBeyond)
        .DistinctBy(e => (e.Cell, e.Face, e.Run))
    );
    bool[] open =
    [
      .. openings.Select((_, i) => _ends.Exists(e => e.Run == i && e.OnFlue)),
    ];
    bool[] bare =
    [
      .. openings.Select((_, i) => _ends.Exists(e => e.Run == i && !e.OnFlue)),
    ];
    IsFrontOpen = bare.Contains(true);
    StackFire[] beyond = [.. _beyond.Where(f => !open[f.Run])];
    List<FlueInlet>[] joined =
    [
      .. openings.Select((o, i) => open[i] ? [] : JoinedAt(_runs[i], o)),
    ];
    StackRun[] runs =
    [
      .. openings.Select(
        (o, i) =>
          new StackRun(
            joined[i].Count + (bare[i] ? 1 : 0),
            IsFront(o) ? 0f : TurnHeads
          )
      ),
    ];
    StackInlet[] inlets =
    [
      .. openings.SelectMany(
        (o, i) =>
          joined[i]
            .Select(w => InletOf(w, IsFront(o)))
            .Concat(bare[i] ? [ColdAir()] : [])
      ),
    ];
    var flows = new float[inlets.Length];
    GasHeat = StackDraught.MixedGasC(
      new StackBore(Courses + InletsUnderShaftM, BoreSideM, FlueSideM),
      airC,
      rates.FlueFriction,
      runs,
      inlets,
      flows
    );
    float head = StackDraught.HeadPa(
      Courses + FireUnderShaftM,
      GasHeat,
      airC,
      rates
    );
    float fireShare = Math.Min(1f, MathF.Sqrt(head / FullHeadPa));

    int[] forges =
    [
      .. joined.Select(
        (j, i) =>
          j.Count(IsForge)
          + beyond.Count(f => f.Run == i && f.Kind != FlueOpeningKind.Boiler)
      ),
    ];
    IsCrowded = forges.Sum() > MostForges;
    HasJoined = _beyond.Length > 0 || _runs.Any(r => r.Inlets.Count > 0);
    int at = 0;
    for (int i = 0; i < joined.Length; i++) {
      bool crowded = forges[i] > MostForgesOnRun;
      bool none = IsCrowded || crowded;
      BlockFacing side = openings[i].Face;
      if (crowded && !_crowdedSides.Contains(side))
        _crowdedSides.Add(side);
      foreach (FlueInlet way in joined[i]) {
        float flow = flows[at++];
        FlueOpening opening = way.Opening;
        if (!opening.Lit)
          continue;
        _flows.Add(flow);
        _fires.Add(
          new StackFire(
            opening.Kind,
            opening.Cell,
            opening.Face,
            opening.Kind switch {
              FlueOpeningKind.Boiler => Math.Min(1f, flow / fullBoiler),
              _ when none => 0f,
              FlueOpeningKind.Hood => 1f,
              _ => fireShare,
            },
            i,
            !opening.PassesAir
          )
        );
      }
      if (bare[i])
        at++;
      foreach (StackFire fire in beyond.Where(f => f.Run == i)) {
        _flows.Add(0f);
        _fires.Add(
          none && fire.Kind != FlueOpeningKind.Boiler
            ? fire with {
              Share = 0f,
            }
            : fire
        );
      }
    }

    bool IsFront(FlueOpening opening) => opening == openings[0];

    StackInlet ColdAir() =>
      new(airC, rates.GasDensityRatio, OpenEndHeads, 0, 0);

    StackInlet InletOf(FlueInlet way, bool front) =>
      way.Opening switch {
        { Kind: FlueOpeningKind.Boiler } boiler => new(
          boiler.GasHeat,
          rates.GasDensityRatio,
          IiexValues.GrateResistance + (front ? 0f : TurnHeads),
          BoilerFlueM + way.Own,
          way.Shared,
          MostKgPerSecond: boiler.Lit ? fullBoiler : float.PositiveInfinity
        ),
        { Kind: FlueOpeningKind.Hood } hood => new(
          hood.GasHeat,
          ForgeGasDensityRatio,
          HoodHeads,
          way.Own,
          way.Shared,
          HeatKw: hood.HeatKw
        ),
        FlueOpening fire => new(
          fire.GasHeat,
          ForgeGasDensityRatio,
          0f,
          way.Own,
          way.Shared,
          MostKgPerSecond: fire.PassesAir ? float.PositiveInfinity : 0f,
          FixedKgPerSecond: fire.PassesAir ? FireKgPerSecond : 0f
        ),
      };
  }

  private static bool IsForge(FlueInlet way) =>
    way.Opening.Kind is FlueOpeningKind.Hood or FlueOpeningKind.Fire;

  // What enters a run and leaves by this opening, the farthest first. An unlit forge lets nothing in.
  private static List<FlueInlet> JoinedAt(FlueRun run, FlueOpening opening) =>
    [
      .. run
        .Inlets.Where(w => w.Opening.Lit || !IsForge(w))
        .Where(w =>
          w.Chimney is { } chimney
          && chimney.Face == opening.Face
          && chimney.Cell.Equals(opening.Cell)
        )
        .OrderByDescending(w => w.Shared),
    ];
}
