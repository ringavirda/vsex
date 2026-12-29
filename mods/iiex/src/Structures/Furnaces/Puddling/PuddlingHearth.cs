using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>Whether a bath can be run off through the cinder tap, and if not why.</summary>
public enum TapReadiness {
  /// <summary>Every ball is drawn, the bath is molten: the cinder can run.</summary>
  Ready,

  /// <summary>The charge has not melted down, or the bed is bare.</summary>
  NoBath,

  /// <summary>The bath has set solid; it is broken out instead.</summary>
  Frozen,

  /// <summary>A gathered ball still stands on the bed.</summary>
  BallStands,

  /// <summary>The bath still holds balls to gather.</summary>
  BallsLeft,

  /// <summary>The bath is still boiling and has not come to nature.</summary>
  Boiling,
}

/// <summary>
/// The puddling furnace's bed: a fettled cast-iron plate of two rows of two places, charged and worked through
/// the door. Held by the furnace standing on it; holds the charge and what it draws, and saves through the
/// furnace's state.
/// </summary>
public class PuddlingHearth {
  private const int Places = PuddlingHearthLayout.PigCapacity;

  /// <summary>Degrees C a piece is laid at when it carries no heat of its own.</summary>
  public const float ColdC = 20f;

  /// <summary>Degrees C the cinder skin of a settling bath stands under the bath.</summary>
  public const float SkinCoolerC = 425f;

  // Time constants of the warming in one melt: the charge comes within a twentieth of the chamber's heat as it melts.
  private const float WarmingsPerMelt = 3f;

  private readonly BlockEntityPuddlingFurnace _owner;

  // Per place, row by row: a whole pig, or the chunks (0 to ChunksPerPlace) of a place with no pig.
  private readonly bool[] _pigs = new bool[Places];
  private readonly int[] _chunks = new int[Places];
  private bool _fettled;

  // The heat bed's place after the four is the fettling's.
  private const int FettlePlace = Places;

  // Degrees C, per place and of the fettling; read only where something lies.
  private readonly SoakBed _heats;

  // The place of each pig or chunk in the order it was laid; the last entry is the next taken back.
  private readonly List<int> _laid = [];

  /// <summary>A bare bed for <paramref name="owner"/>; marks the owner dirty on every change.</summary>
  /// <param name="owner">The furnace the bed is the hearth of.</param>
  public PuddlingHearth(BlockEntityPuddlingFurnace owner) {
    _owner = owner;
    _heats = new SoakBed(
      Places + 1,
      i => i == FettlePlace ? _fettled : UnitsAt(i) > 0,
      ColdC
    );
    _heats.Lay(FettlePlace, ColdC);
  }

  /// <summary>Whole pigs on the bed.</summary>
  public int PigCount => _pigs.Count(p => p);

  /// <summary>Pig chunks on the bed, over every place.</summary>
  public int ChunkCount => _chunks.Sum();

  /// <summary>Metal units laid on the bed: the pigs and the chunks.</summary>
  public int ChargeUnits =>
    PigCount * ItemPig.PigUnits + _chunks.Sum() * ItemPig.ChunkUnits;

  /// <summary>True once the bed holds a full heat's metal, which is every place a pig.</summary>
  public bool IsFullyCharged =>
    ChargeUnits >= PuddlingHearthLayout.PigCapacity * ItemPig.PigUnits;

  #region Heat

  /// <summary>The heat of what lies on the bed, degrees C: the pigs and chunks by weight, the fettling alone under no
  /// metal. Null on a bare bed and once the bath has formed, which stands at the chamber's heat.</summary>
  public float? ChargeHeat {
    get {
      if (HasBath)
        return null;
      if (ChargeUnits == 0)
        return _fettled ? _heats.HeatAt(FettlePlace) : null;
      float sum = 0f;
      for (int i = 0; i < Places; i++)
        sum += UnitsAt(i) * _heats.HeatAt(i);
      return sum / ChargeUnits;
    }
  }

  /// <summary>The heat of the drawn element at <paramref name="path"/>, degrees C: a pig's or chunk's place, the
  /// fettling's, for the tap canal the fettling's when the bed is fettled and the cold of a bare sole when not, or the
  /// bath's for everything else and for all of it once the bath has formed, less <see cref="SkinCoolerC"/> for the
  /// cinder skin.</summary>
  internal float HeatOf(string path) {
    if (path.StartsWith("Skin/", StringComparison.Ordinal))
      return _owner.BathTemperature - SkinCoolerC;
    if (HasBath)
      return _owner.BathTemperature;
    int place = PuddlingHearthLayout.PlaceAt(path);
    return place >= 0 ? _heats.HeatAt(place)
      : path.StartsWith("Fettle/", StringComparison.Ordinal)
        ? _heats.HeatAt(FettlePlace)
      : path.StartsWith(
        PuddlingHearthLayout.TapCanalElement + "/",
        StringComparison.Ordinal
      )
        ? (_fettled ? _heats.HeatAt(FettlePlace) : ColdC)
      : _owner.BathTemperature;
  }

  /// <summary>Moves the heat of everything laid on the bed toward the chamber's, up or down, at a rate that closes
  /// all but a twentieth of the gap in <see cref="IiexValues.PuddlingMeltHours"/>. Nothing with a bath standing.</summary>
  /// <param name="hours">Game hours that have passed; 0 or less does nothing.</param>
  public void Soak(float hours) {
    if (hours <= 0f || ChargeHeat is null)
      return;
    float chamber = _owner.BathTemperature;
    float meltHours = Math.Max(IiexValues.PuddlingMeltHours, 1e-6f);
    float rate = IiexValues.PuddlingPace * WarmingsPerMelt;
    float moved = _heats.Soak(
      chamber,
      rate,
      hours,
      bothWays: true,
      capacity: meltHours
    );
    if (moved > 0.1f)
      _owner.MarkDirty();
  }

  private int UnitsAt(int place) =>
    _pigs[place] ? ItemPig.PigUnits : _chunks[place] * ItemPig.ChunkUnits;

  #endregion

  #region Melting

  private float _meltProgress;

  /// <summary>How far the charge has melted down, 0-1.</summary>
  public float MeltProgress => _meltProgress;

  /// <summary>True once the pigs are gone and the bath is standing.</summary>
  public bool HasBath => _meltProgress >= 1f && _meltedUnits > 0;

  private bool _frozen;

  /// <summary>True once the bath has gone solid in the bed.</summary>
  public bool IsFrozen => _frozen;

  /// <summary>Sets the bath solid. Called by the furnace as its cooling chamber crosses the process line, never by a player.</summary>
  public void FreezeBath() {
    if (!HasBath || _frozen)
      return;
    _frozen = true;
    Changed();
  }

  private int _meltedUnits;

  /// <summary>Metal units in the bath - what the charge weighed when it went down.</summary>
  public int BathUnits => _meltedUnits;

  /// <summary>Melts <paramref name="fraction"/> of a full charge down; the bath forms at 1, boiling, worked and carbon whole.</summary>
  /// <returns>True once the bath has just formed.</returns>
  public bool MeltDown(float fraction) {
    if (HasBath || ChargeUnits == 0 || fraction <= 0f)
      return false;

    _meltProgress = GameMath.Clamp(_meltProgress + fraction, 0f, 1f);
    if (_meltProgress < 1f) {
      _owner.MarkDirty();
      return false;
    }

    _meltedUnits = ChargeUnits;
    _carbon = 1f;
    _stirAge = 0f;
    _lostUnits = 0f;
    ClearCharge();
    Changed();
    return true;
  }

  private float _carbon = 1f;

  /// <summary>Carbon left in the bath: 1 as it forms, 0 once the iron has come to nature.</summary>
  public float Carbon => _carbon;

  private float _stirAge;

  /// <summary>Game hours since the bath was last worked; 0 as it forms and at every stroke before nature. A gathering
  /// stroke leaves it running.</summary>
  public float StirAge => _stirAge;

  private float _lostUnits;

  /// <summary>Metal units the bath has burned to the cinder, fractions counted; whole units come off the iron.</summary>
  public float LostUnits => _lostUnits;

  /// <summary>What the bath is doing, which the bed draws: <see cref="BathPhase.Bath"/> with no bath or a frozen one,
  /// <see cref="BathPhase.Boil"/> while the carbon is between <see cref="PuddlingHearthLayout.BoilDroppingCarbon"/>
  /// and <see cref="PuddlingHearthLayout.BoilRisingCarbon"/>, <see cref="BathPhase.Nature"/> with balls left to gather
  /// and <see cref="BathPhase.Drawn"/> without.</summary>
  public BathPhase Phase =>
    !HasBath || _frozen ? BathPhase.Bath
    : AtNature ? (BallsRemaining > 0 ? BathPhase.Nature : BathPhase.Drawn)
    : _carbon > PuddlingHearthLayout.BoilRisingCarbon
    || _carbon < PuddlingHearthLayout.BoilDroppingCarbon
      ? BathPhase.Bath
    : BathPhase.Boil;

  /// <summary>Whether a bath before nature has gone unworked for half the hold and shows its cinder skin.</summary>
  public bool ShowsSkin =>
    HasBath
    && !_frozen
    && !AtNature
    && _stirAge >= IiexValues.PuddlingStirHoldHours / 2f;

  /// <summary>Whether the boil has gone unworked for half the hold with the damper open: it needs the rabble before the
  /// iron starts to burn. False at nature and for a frozen bath.</summary>
  public bool NeedsRabble =>
    HasBath
    && !_frozen
    && !AtNature
    && !_owner.DamperShut
    && _stirAge >= IiexValues.PuddlingStirHoldHours / 2f;

  /// <summary>Whether the bath has boiled out and come to nature.</summary>
  public bool AtNature => HasBath && _carbon <= 0f;

  /// <summary>Metal units still in the bath: what melted, less the burned and the gathered.</summary>
  public int IronUnits =>
    HasBath
      ? Math.Max(
        0,
        _meltedUnits
          - (int)Math.Floor(_lostUnits)
          - _ballsMade * WroughtBallItemDefinitions.BallUnits
          - _brokenOut
      )
      : 0;

  /// <summary>
  /// Advances the charge by <paramref name="dt"/> game hours: melts it down, then boils the bath, burns its
  /// iron to the cinder and ages the stir. Does nothing with no charge, a frozen bath or a bath under a shut damper.
  /// </summary>
  /// <param name="dt">Game hours the furnace's cycle covers, at most a fraction of an hour.</param>
  /// <param name="heat">The furnace's heat factor, 1 at the process temperature.</param>
  public void Work(float dt, float heat) {
    if (_frozen || dt <= 0f)
      return;
    float pace = IiexValues.PuddlingPace;
    if (!HasBath) {
      MeltDown(dt * pace * heat / IiexValues.PuddlingMeltHours);
      return;
    }
    if (_owner.DamperShut)
      return;

    float stir = dt * pace;
    float unworked = MeanUnworked(
      _stirAge,
      stir,
      IiexValues.PuddlingStirHoldHours,
      IiexValues.PuddlingStirSettleHours
    );
    float iron =
      _meltedUnits
      - (int)Math.Floor(_lostUnits)
      - _ballsMade * WroughtBallItemDefinitions.BallUnits;
    float rate = stir * heat;
    if (_carbon > 0f) {
      float worked =
        IiexValues.PuddlingBoilHours / IiexValues.PuddlingBoilHoursUnworked;
      _carbon = Math.Max(
        0f,
        _carbon
          - rate
            / IiexValues.PuddlingBoilHours
            * (1f - (1f - worked) * unworked)
      );
      _lostUnits += BurnedOf(
        iron,
        rate * IiexValues.PuddlingBoilWastePerHour * unworked
      );
    } else if (iron >= WroughtBallItemDefinitions.BallUnits)
      _lostUnits += BurnedOf(
        iron,
        rate * IiexValues.PuddlingNatureWastePerHour * unworked
      );
    _stirAge += stir;
    _owner.MarkDirty();
  }

  private static float BurnedOf(float iron, float exponent) =>
    iron * (1f - (float)Math.Exp(-exponent));

  /// <summary>
  /// The mean of the unworked share u(a) = clamp((a - <paramref name="hold"/>) / <paramref name="settle"/>, 0, 1)
  /// over the stir ages from <paramref name="age"/> to <paramref name="age"/> + <paramref name="span"/>, exact.
  /// </summary>
  /// <param name="age">Game hours since the last stroke at the step's start.</param>
  /// <param name="span">Game hours of stir the step covers; 0 or less returns u at <paramref name="age"/>.</param>
  /// <param name="hold">Game hours a stroke keeps the bath worked.</param>
  /// <param name="settle">Game hours the bath then takes to settle; 0 or less settles it at once.</param>
  /// <returns>The mean share, 0 (worked) to 1 (settled).</returns>
  public static float MeanUnworked(
    float age,
    float span,
    float hold,
    float settle
  ) {
    settle = Math.Max(settle, 1e-6f);
    if (span <= 0f)
      return Math.Clamp((age - hold) / settle, 0f, 1f);
    return (float)(
      (Integral(age + span, hold, settle) - Integral(age, hold, settle)) / span
    );
  }

  private static double Integral(double a, double hold, double settle) =>
    a <= hold ? 0.0
    : a <= hold + settle ? (a - hold) * (a - hold) / (2.0 * settle)
    : settle / 2.0 + (a - hold - settle);

  /// <summary>The furnace this bed is the hearth of.</summary>
  public BlockEntityPuddlingFurnace Furnace => _owner;

  private int _balls;

  /// <summary>Balls gathered out of the bath and not yet drawn off the bed.</summary>
  public int BallsOnBed => _balls;

  /// <summary>Balls this bath still has in it to gather: none before it has come to nature, then what its iron makes.</summary>
  public int BallsRemaining =>
    AtNature ? IronUnits / WroughtBallItemDefinitions.BallUnits : 0;

  private int _ballsMade;

  /// <summary>Whether the bath has nothing left to gather: gathered dry or set solid.</summary>
  public bool IsWorkedOut =>
    HasBath && (_frozen || (AtNature && BallsRemaining == 0));

  /// <summary>
  /// A rabble stroke. Before nature it works the bath, restarting its stir, and gathers nothing; at nature it gathers
  /// one ball and the stir runs on. The chamber's heat is the caller's check
  /// (<see cref="BlockEntityPuddlingFurnace.GatherRefusal"/>).
  /// </summary>
  /// <returns>False with no bath, a frozen bath or nothing left to gather.</returns>
  public bool TryRabble() {
    if (!HasBath || _frozen || (AtNature && BallsRemaining == 0))
      return false;
    if (AtNature) {
      _ballsMade++;
      _balls++;
    } else
      _stirAge = 0f;
    Changed();
    return true;
  }

  /// <summary>Takes one gathered ball off the bed. Refused when none is standing.</summary>
  public bool TryDrawBall() {
    if (_balls <= 0)
      return false;
    _balls--;
    Changed();
    return true;
  }

  private long _lastStrokeMs;

  /// <summary>Whether the puddler is ready for another stroke of the rabble.</summary>
  public bool StrokeReady =>
    _owner.Api == null
    || _owner.Api.World.ElapsedMilliseconds - _lastStrokeMs
      >= (long)(IiexValues.PuddlingStrokeCooldownSec * 1000f);

  /// <summary>Starts the cooldown. Called when a stroke is accepted, not when one is refused.</summary>
  public void MarkStroke() {
    if (_owner.Api != null)
      _lastStrokeMs = _owner.Api.World.ElapsedMilliseconds;
  }

  private int _cinderRun;

  /// <summary>The spent fettling plus, once the bath has come to nature, the iron it burned and the remainder under one ball, which run off with it; less what the tap has run off.</summary>
  public int CinderUnits =>
    !HasBath
      ? 0
      : Math.Max(
        0,
        PuddlingHearthLayout.HeatCinderUnits
          + (
            AtNature
              ? _meltedUnits
                - (_ballsMade + BallsRemaining)
                  * WroughtBallItemDefinitions.BallUnits
              : 0
          )
          - _cinderRun
      );

  /// <summary>Why the bath cannot be tapped, or <see cref="TapReadiness.Ready"/>.</summary>
  public TapReadiness TapState =>
    !HasBath ? TapReadiness.NoBath
    : _frozen ? TapReadiness.Frozen
    : _balls > 0 ? TapReadiness.BallStands
    : !AtNature ? TapReadiness.Boiling
    : BallsRemaining > 0 ? TapReadiness.BallsLeft
    : TapReadiness.Ready;

  /// <summary>Takes up to <paramref name="units"/> of the bath's cinder off for the tap to run; the bed is left bare once it is all gone.</summary>
  /// <returns>The units taken; the caller has checked <see cref="TapState"/>.</returns>
  public int RunCinder(int units) {
    int taken = Math.Clamp(units, 0, CinderUnits);
    _cinderRun += taken;
    if (CinderUnits == 0)
      ClearBed();
    else
      Changed();
    return taken;
  }

  // Units taken out of a set bath by chisel and hammer.
  private int _brokenOut;

  private const int BitUnits = 5;
  private const string PigBitCode = "metalbit-pigiron";

  // A bath that set before the boil began is still pig.
  private (string Lump, string Chunk, string Bit) SetIron =>
    _carbon > PuddlingHearthLayout.BoilRisingCarbon
      ? (SetIronItemDefinitions.PigLumpCode, ItemPig.ChunkCode, PigBitCode)
      : (
        SetIronItemDefinitions.DecarburizedLumpCode,
        SetIronItemDefinitions.DecarburizedChunkCode,
        SetIronItemDefinitions.DecarburizedBitCode
      );

  /// <summary>One hit of the chisel on a set bath with no ball on the bed: takes one lump, chunk or bit of its
  /// iron. A lump comes with the chance <see cref="IiexValues.PuddlingBreakLumpChance"/>, or the units left over
  /// <see cref="IiexValues.PuddlingBreakLumpUnits"/> when that is less; failing it a chunk with
  /// <see cref="IiexValues.PuddlingBreakChunkChance"/>, else a bit; neither lump nor chunk larger than what is left.
  /// The bed is cleared once less than a bit (5 u) is left, and that remainder is lost.</summary>
  /// <param name="random">The source of the two rolls.</param>
  /// <param name="piece">The item code taken, in the hearth's domain; null when the hit took nothing.</param>
  /// <returns>False, changing nothing, unless <see cref="CanCleanOut"/>.</returns>
  public bool TryBreakOut(Random random, out string? piece) {
    piece = null;
    if (!CanCleanOut)
      return false;
    int left = IronUnits;
    var (lump, chunk, bit) = SetIron;
    int units = 0;
    if (
      left >= ItemPig.PigUnits
      && random.NextDouble()
        < Math.Min(
          IiexValues.PuddlingBreakLumpChance,
          left / (double)IiexValues.PuddlingBreakLumpUnits
        )
    )
      (piece, units) = (lump, ItemPig.PigUnits);
    else if (
      left >= ItemPig.ChunkUnits
      && random.NextDouble() < IiexValues.PuddlingBreakChunkChance
    )
      (piece, units) = (chunk, ItemPig.ChunkUnits);
    else if (left >= BitUnits)
      (piece, units) = (bit, BitUnits);
    _brokenOut += units;
    if (IronUnits < BitUnits)
      ClearBed();
    else
      Changed();
    return true;
  }

  private long _lastHitMs;

  /// <summary>Whether the chisel is ready for another hit on the set bath.</summary>
  public bool HitReady =>
    _owner.Api == null
    || _owner.Api.World.ElapsedMilliseconds - _lastHitMs
      >= (long)(IiexValues.PuddlingBreakHitSec * 1000f);

  /// <summary>Starts the wait between hits. Called when a hit is taken.</summary>
  public void MarkHit() {
    if (_owner.Api != null)
      _lastHitMs = _owner.Api.World.ElapsedMilliseconds;
  }

  /// <summary>The eighths, 1..8, of its height the set surface is drawn at: the share of the iron not yet broken
  /// out, rounded up.</summary>
  internal int SurfaceEighths =>
    _brokenOut == 0 || !HasBath
      ? 8
      : Math.Clamp(
        (int)Math.Ceiling(8.0 * IronUnits / (IronUnits + _brokenOut)),
        1,
        8
      );

  /// <summary>Whether the furnace's cinder tap is broken out.</summary>
  public bool TapOpen => !_owner.IsPlugged;

  #endregion

  #region Charging

  /// <summary>Lays the whole bed's fettling, both rows at once. Returns false if the bed is fettled,
  /// has begun to melt, or the cinder tap stands open.</summary>
  /// <param name="heatC">The fettle's heat, degrees C.</param>
  public bool TryFettle(float heatC = ColdC) {
    if (_meltProgress > 0f || TapOpen || _fettled)
      return false;
    _fettled = true;
    _heats.Lay(FettlePlace, heatC);
    Changed();
    return true;
  }

  /// <summary>
  /// Lays one pig in the first free place of <paramref name="row"/>; requires the bed fettled.
  /// </summary>
  /// <param name="row">The row, 0 at the fire end.</param>
  /// <param name="heatC">The pig's heat, degrees C.</param>
  /// <returns>False when the bed is not fettled, a heat has begun, <paramref name="row"/> is outside
  /// the bed, or it has no free place.</returns>
  public bool TryChargePig(int row, float heatC = ColdC) {
    if (!CanCharge(row))
      return false;
    for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++) {
      int place = PuddlingHearthLayout.PlaceOf(row, i);
      if (_pigs[place] || _chunks[place] > 0)
        continue;
      _pigs[place] = true;
      _heats.Lay(place, heatC);
      _laid.Add(place);
      Changed();
      return true;
    }
    return false;
  }

  /// <summary>
  /// Lays one pig chunk in <paramref name="row"/>, on a place already holding chunks before a free one; the
  /// chunks of a place share their heat.
  /// </summary>
  /// <param name="row">The row, 0 at the fire end.</param>
  /// <param name="heatC">The chunk's heat, degrees C.</param>
  /// <returns>False when the bed is not fettled, a heat has begun, <paramref name="row"/> is outside
  /// the bed, or every place is a pig or three chunks.</returns>
  public bool TryChargeChunk(int row, float heatC = ColdC) {
    if (!CanCharge(row))
      return false;
    int free = -1;
    for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++) {
      int place = PuddlingHearthLayout.PlaceOf(row, i);
      if (_pigs[place])
        continue;
      if (_chunks[place] is > 0 and < PuddlingHearthLayout.ChunksPerPlace) {
        _heats.Lay(
          place,
          (_heats.HeatAt(place) * _chunks[place] + heatC) / (_chunks[place] + 1)
        );
        _chunks[place]++;
        _laid.Add(place);
        Changed();
        return true;
      }
      if (_chunks[place] == 0 && free < 0)
        free = place;
    }
    if (free < 0)
      return false;
    _chunks[free] = 1;
    _heats.Lay(free, heatC);
    _laid.Add(free);
    Changed();
    return true;
  }

  /// <summary>Whether <see cref="TryTakeBack"/> would give a pig or chunk back: something is laid and no heat has
  /// begun.</summary>
  public bool CanTakeBack =>
    _meltProgress <= 0f && (PigCount > 0 || ChunkCount > 0);

  /// <summary>Takes the last-laid pig or chunk off the bed; the fettling stays. A bed loaded without its laying
  /// order gives the highest-numbered place first.</summary>
  /// <returns>The item path of the pig (<see cref="ItemPig.Code"/>) or chunk (<see cref="ItemPig.ChunkCode"/>)
  /// taken, or null when nothing is laid or the charge has begun to melt.</returns>
  public string? TryTakeBack() => TryTakeBack(out _);

  /// <inheritdoc cref="TryTakeBack()"/>
  /// <param name="heatC">The heat of the piece taken, degrees C; <see cref="ColdC"/> when nothing is.</param>
  public string? TryTakeBack(out float heatC) {
    heatC = ColdC;
    if (!CanTakeBack)
      return null;
    int place = -1;
    while (_laid.Count > 0 && place < 0) {
      int last = _laid[^1];
      _laid.RemoveAt(_laid.Count - 1);
      if (_pigs[last] || _chunks[last] > 0)
        place = last;
    }
    if (place < 0)
      place = Array.FindLastIndex(
        Enumerable.Range(0, Places).ToArray(),
        i => _pigs[i] || _chunks[i] > 0
      );
    heatC = _heats.HeatAt(place);
    string code;
    if (_pigs[place]) {
      _pigs[place] = false;
      code = ItemPig.Code;
    } else {
      _chunks[place]--;
      code = ItemPig.ChunkCode;
    }
    if (UnitsAt(place) == 0)
      _heats.Take(place);
    Changed();
    return code;
  }

  /// <summary>Whether <see cref="TryFettle"/> would lay the fettling.</summary>
  public bool CanFettle => _meltProgress <= 0f && !TapOpen && !_fettled;

  /// <summary>Whether the bed's fettling is laid, which a bed keeps until it is cleaned out.</summary>
  public bool IsFettled => _fettled;

  /// <summary>Whether a pig or a pig chunk would go into <paramref name="row"/>: the bed is fettled, no heat has
  /// begun and a place of the row is not a pig or three chunks.</summary>
  public bool CanTakeCharge(int row) {
    if (!CanCharge(row))
      return false;
    for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++) {
      int place = PuddlingHearthLayout.PlaceOf(row, i);
      if (!_pigs[place] && _chunks[place] < PuddlingHearthLayout.ChunksPerPlace)
        return true;
    }
    return false;
  }

  /// <summary>The nearest row from <paramref name="row"/> toward the flue end that <see cref="CanTakeCharge"/>, or
  /// <paramref name="row"/> itself when none does.</summary>
  public int NearestChargeRow(int row) {
    for (int r = Math.Max(row, 0); r < PuddlingHearthLayout.Rows; r++)
      if (CanTakeCharge(r))
        return r;
    return row;
  }

  /// <summary>Whether <see cref="TryRabble"/> would work the bath: a bath that is neither frozen nor gathered dry.</summary>
  public bool CanRabble => HasBath && !IsWorkedOut;

  /// <summary>Whether <see cref="TryBreakOut"/> would take from the bed: a set bath with no ball standing on it.</summary>
  public bool CanCleanOut => HasBath && _frozen && BallsOnBed == 0;

  private bool CanCharge(int row) =>
    _meltProgress <= 0f
    && _fettled
    && row >= 0
    && row < PuddlingHearthLayout.Rows;

  /// <summary>Whether the bed still wants fettling before it can take a pig.</summary>
  public bool NeedsFettle => !_fettled;

  private void ClearCharge() {
    Array.Clear(_pigs);
    Array.Clear(_chunks);
    _laid.Clear();
  }

  /// <summary>Clears the bed after a heat: pigs, chunks and fettling at once.</summary>
  public void ClearBed() {
    ClearCharge();
    _fettled = false;
    _meltProgress = 0f;
    _meltedUnits = 0;
    _brokenOut = 0;
    _carbon = 1f;
    _stirAge = 0f;
    _lostUnits = 0f;
    _balls = 0;
    _ballsMade = 0;
    _cinderRun = 0;
    _frozen = false;
    Changed();
  }

  private void Changed() {
    _owner.MarkDirty();
    if (_owner.Api?.Side == EnumAppSide.Client)
      _owner.Api.World.BlockAccessor.MarkBlockDirty(_owner.Pos);
    else
      _owner.RelightGlow();
  }

  #endregion

  #region Breaking

  /// <summary>What the bed gives up when its furnace is broken: the whole pigs, the pig chunks and the gathered
  /// balls it holds, each at its heat. With no bath yet, the fettling it was laid with
  /// (<see cref="FettleItemDefinitions.PerBed"/> of them). Once a bath has formed,
  /// <see cref="IiexValues.PuddlingCinderPerHeat"/> tap cinder instead, and a set bath's iron as lumps, chunks and
  /// bits, largest first; a live bath and its slag are lost.</summary>
  /// <param name="world">The world the items are looked up in.</param>
  /// <returns>One stack per item kind; empty for a bare bed. A ball and set iron carry the bath's temperature.</returns>
  public IReadOnlyList<ItemStack> BreakDrops(IWorldAccessor world) {
    string domain = _owner.Block.Code.Domain;
    var drops = new List<ItemStack>();
    void Add(string code, int count, float? temperature = null) {
      if (
        count <= 0
        || world.GetItem(new AssetLocation(domain, code)) is not { } item
      )
        return;
      var stack = new ItemStack(item, count);
      if (temperature is { } t and > ColdC)
        stack.Collectible.SetTemperature(world, stack, t);
      drops.Add(stack);
    }
    float? Mean(System.Func<int, int> count) {
      int n = Enumerable.Range(0, Places).Sum(count);
      return n == 0
        ? null
        : Enumerable.Range(0, Places).Sum(i => count(i) * _heats.HeatAt(i)) / n;
    }
    Add(ItemPig.Code, PigCount, Mean(i => _pigs[i] ? 1 : 0));
    Add(ItemPig.ChunkCode, ChunkCount, Mean(i => _chunks[i]));
    Add(WroughtBallItemDefinitions.Code, _balls, _owner.BathTemperature);
    if (!HasBath) {
      if (_fettled)
        Add(FettleItemDefinitions.Code, FettleItemDefinitions.PerBed);
      return drops;
    }
    Add(FettleItemDefinitions.TapCinderCode, IiexValues.PuddlingCinderPerHeat);
    if (_frozen) {
      var (lump, chunk, bit) = SetIron;
      int left = IronUnits;
      float heat = _owner.BathTemperature;
      Add(lump, left / ItemPig.PigUnits, heat);
      left %= ItemPig.PigUnits;
      Add(chunk, left / ItemPig.ChunkUnits, heat);
      Add(bit, left % ItemPig.ChunkUnits / BitUnits, heat);
    }
    return drops;
  }

  #endregion

  #region Render

  /// <summary>The key the bed's drawing is cached under beside the construction stage: every state it reads.</summary>
  internal string MeshKey =>
    string.Join(',', _pigs)
    + "|"
    + string.Join(',', _chunks)
    + "|"
    + _fettled
    + "|"
    + _balls
    + "|"
    + HasBath
    + "|"
    + IsFrozen
    + "|"
    + Phase
    + "|"
    + ShowsSkin
    + "|"
    + BallsRemaining
    + "|"
    + SurfaceEighths;

  /// <summary>The texture key the tap canal is faced in: the bed's surface.</summary>
  internal string CanalTexture => PuddlingHearthLayout.CanalTexture(_fettled);

  /// <summary>The shape elements the hearth draws for what it holds over its built stages.</summary>
  /// <param name="stage">The last construction stage built, an index into <see cref="PuddlingHearthLayout.StageElements"/>.</param>
  /// <param name="constructed">Whether every stage is built; the stage is then ignored.</param>
  /// <param name="lined">The lined courses, a mask as <see cref="PuddlingHearthLayout.LinedCourses"/>.</param>
  internal string[] DrawnElements(int stage, bool constructed, int lined) =>
    PuddlingHearthLayout.ElementsFor(
      _pigs,
      _chunks,
      _fettled,
      _balls,
      HasBath,
      constructed
        ? null
        : PuddlingHearthLayout.StageElements.Take(stage + 1).SelectMany(e => e),
      Phase,
      ShowsSkin,
      BallsRemaining,
      constructed ? null : stage,
      _owner.IsPlugged,
      lined
    );

  #endregion

  #region Serialization

  /// <summary>Declares the bed's keys on the furnace's state: the places, the fettling and the bath.</summary>
  /// <param name="state">The owner's state being declared.</param>
  public void Declare(ExBlockState state) {
    // Clamped on read: an edited or older save must not ask for a chunk element the shape lacks.
    for (int i = 0; i < Places; i++) {
      int place = i;
      state.Bool("pig" + place, () => _pigs[place], v => _pigs[place] = v);
      state.Int(
        "chunks" + place,
        () => _chunks[place],
        v =>
          _chunks[place] = GameMath.Clamp(
            v,
            0,
            PuddlingHearthLayout.ChunksPerPlace
          )
      );
    }
    state.Bool("fettled", () => _fettled, v => _fettled = v);
    _heats.Declare(
      state,
      "chargeHeat",
      [
        .. Enumerable.Range(0, Places).Select(i => "placeHeat" + i),
        "fettleHeat",
      ]
    );
    state.String(
      "laid",
      () => string.Join(',', _laid),
      v => {
        _laid.Clear();
        foreach (
          string part in (v ?? "").Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries
          )
        )
          if (int.TryParse(part, out int place) && place >= 0 && place < Places)
            _laid.Add(place);
      }
    );
    state.Float(
      "meltProgress",
      () => _meltProgress,
      v => _meltProgress = GameMath.Clamp(v, 0f, 1f)
    );
    state.Int(
      "meltedUnits",
      () => _meltedUnits,
      v =>
        _meltedUnits = GameMath.Clamp(
          v,
          0,
          PuddlingHearthLayout.PigCapacity * ItemPig.PigUnits
        )
    );
    state.Int(
      "brokenOut",
      () => _brokenOut,
      v => _brokenOut = GameMath.Clamp(v, 0, _meltedUnits)
    );
    state.Float(
      "carbon",
      () => _carbon,
      v => _carbon = GameMath.Clamp(v, 0f, 1f)
    );
    state.Float("stirAge", () => _stirAge, v => _stirAge = Math.Max(0f, v));
    state.Float(
      "lostUnits",
      () => _lostUnits,
      v => _lostUnits = GameMath.Clamp(v, 0f, _meltedUnits)
    );
    state.Int(
      "ballsMade",
      () => _ballsMade,
      v =>
        _ballsMade = GameMath.Clamp(
          v,
          0,
          _meltedUnits / WroughtBallItemDefinitions.BallUnits
        )
    );
    state.Int(
      "balls",
      () => _balls,
      v => _balls = GameMath.Clamp(v, 0, _ballsMade)
    );
    state.Int(
      "cinderRun",
      () => _cinderRun,
      v =>
        _cinderRun = GameMath.Clamp(
          v,
          0,
          PuddlingHearthLayout.HeatCinderUnits + _meltedUnits
        )
    );
    state.Bool("bathFrozen", () => _frozen, v => _frozen = v);
  }

  #endregion
}
