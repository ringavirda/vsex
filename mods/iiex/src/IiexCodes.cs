using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;

namespace IronIndustryExpanded;

/// <summary>
/// The iiex layout codes that cannot be generated: alternations, and fitting codes that differ by
/// one dash-separated word. Generated codes stay in <see cref="IiexBlocks"/>;
/// <see cref="ExpandedLib.Definitions.VanillaCodes"/> holds the vanilla blocks.
/// </summary>
public static class IiexCodes {
  #region Furnace cells

  // The kinds without a lining: a cell that takes a brick bare takes it in every one of them.
  private const string BandedKinds =
    "face|corner|cornerleft|cornerright|end|thin|thincorner|step|stepcorner|head|headcorner";
  private const string HoopedKinds =
    "face|corner|thin|thincorner|plain|thinplain|step|stepcorner|taper1|taper1corner|taper2|taper2corner";

  private const string StrappedTier =
    "bandedbrick-("
    + BandedKinds
    + ")-tier[123]-(n|e|s|w)|bandedbrick-plain-tier[123]|hoopedbrick-("
    + HoopedKinds
    + ")-tier[123]-(n|e|s|w)";

  private const string StrappedFoot =
    "bandedbrick-("
    + BandedKinds
    + ")-"
    + FootBrick
    + "-[nesw]|bandedbrick-plain-"
    + FootBrick
    + "|hoopedbrick-("
    + HoopedKinds
    + ")-"
    + FootBrick
    + "-[nesw]";

  private const string FootBrick =
    "(fire|black|brown|cream|gray|orange|red|tan|clinker|tier[123])";

  /// <summary>Refractory brick of any tier, bare, banded or hooped.</summary>
  public const string RefractoryBrick =
    "*:@(refractorybricks-good-tier.*|" + StrappedTier + ")";

  /// <summary>Fire brick, bare, banded or hooped.</summary>
  public const string FireBrick =
    "*:@(claybricks-good-fire|bandedbrick-("
    + BandedKinds
    + ")-fire-(n|e|s|w)|bandedbrick-plain-fire|hoopedbrick-("
    + HoopedKinds
    + ")-fire-(n|e|s|w))";

  /// <summary>Any brick of <see cref="ExpandedLib.Definitions.VanillaCodes.AnyBricks"/>, bare, banded or
  /// hooped.</summary>
  public const string AnyBrick =
    "*:@(claybricks-(good-fire|clinkerrough)|refractorybricks-good-.*|brickcourse-.*|bandedbrick-("
    + BandedKinds
    + "|plain)-.*|hoopedbrick-("
    + HoopedKinds
    + ")-.*)";

  // Both describe a shaft furnace's interior.

  /// <summary>A shaft cell holding a layered charge, a vanilla pile, or nothing. The leading
  /// <c>*:</c> is required, or the alternation excludes <c>iiex:furnace-chargepile</c>.</summary>
  public const string ChargeShaft = "*:@(air|coalpile|furnace-chargepile)";

  /// <summary>The hearth floor of a shaft furnace: <see cref="ChargeShaft"/> plus the pool a
  /// furnace leaves standing there; the metal member is a regex, spelled
  /// <c>hearthmetal-.*</c>.</summary>
  public const string HearthCell =
    "*:@(air|coalpile|furnace-chargepile|hearthmetal-.*)";

  /// <summary>A lining cell of a shaft furnace: refractory brick of any tier, plain, banded or hooped, or a common
  /// brick in a lined kind, banded and hooped too. A common brick with no lining is refused, banded or not.</summary>
  public const string Lining =
    "*:@(refractorybricks-good-tier.*|"
    + StrappedTier
    + "|bandedbrick-(lined|linedcorner|linedface)-[a-z0-9]+-(n|e|s|w)|hoopedbrick-linedface-[a-z0-9]+-(n|e|s|w))";

  /// <summary>A stack cell of a shaft furnace on its outer surface: banded brick of any brick of the group, in any kind the band leaves,
  /// plain-banded included. A plain, hooped or unbanded brick does not count.</summary>
  public const string Stack =
    "*:@(bandedbrick-(face|corner|cornerleft|cornerright|end)-[a-z0-9]+-(n|e|s|w)|bandedbrick-plain-[a-z0-9]+)";

  /// <summary>A stack cell of a shaft furnace inside the outer surface: any brick, plain, banded or hooped.</summary>
  public const string StackFill =
    "*:@(claybricks-(good-fire|clinkerrough)|refractorybricks-good-.*|brickcourse-.*|bandedbrick-("
    + BandedKinds
    + ")-[a-z0-9]+-(n|e|s|w)|bandedbrick-plain-[a-z0-9]+|hoopedbrick-("
    + HoopedKinds
    + ")-[a-z0-9]+-(n|e|s|w))";

  /// <summary>A laid cell of the cupola in the middle of a side: a hooped or banded brick that is refractory tier 1
  /// or better, or lined; plain refractory brick and a common brick still to be lined do not count.</summary>
  public const string CupolaLining =
    "*:@(hoopedbrick-face-tier1-n|hoopedbrick-(face|corner|plain)-tier[123]-(n|e|s|w)|bandedbrick-(face|corner)-tier[123]-(n|e|s|w)|bandedbrick-plain-tier[123]|(hoopedbrick|bandedbrick)-linedface-[a-z0-9]+-(n|e|s|w))";

  /// <summary>A laid corner cell of the cupola: a hooped or banded brick of any kind of brick, face, corner or plain;
  /// plain brick does not count.</summary>
  public const string Hooped =
    "*:@(hoopedbrick-face-tier1-n|hoopedbrick-(face|corner|plain)-[a-z0-9]+-(n|e|s|w)|bandedbrick-(face|corner)-[a-z0-9]+-(n|e|s|w)|bandedbrick-plain-[a-z0-9]+)";

  /// <summary>A cell of the puddling furnace's chimney ring: a thin hooped or small banded brick, face or corner,
  /// in a common colour, fire brick or any refractory tier, or banded rough clinker. The first alternative is the
  /// brick an outline draws.</summary>
  public const string PuddlingRing =
    "*:@(hoopedbrick-thin-red-n|(hoopedbrick|bandedbrick)-(thin|thincorner)-("
    + ChimneyBricks.RingCommon
    + "|"
    + ChimneyBricks.RingOpen
    + ")-(n|e|s|w)|bandedbrick-(thin|thincorner)-clinkerrough-(n|e|s|w))";

  /// <summary>A cell of the smoke stack's shaft: a hooped or banded brick, wide or narrow, in any brick its iron
  /// takes. The first alternative is the brick an outline draws.</summary>
  public const string StackRing =
    "*:@(hoopedbrick-thin-red-n|hoopedbrick-(face|corner|thin|thincorner|step|stepcorner|taper1|taper1corner|taper2|taper2corner)-[a-z0-9]+-(n|e|s|w)|bandedbrick-(face|corner|cornerleft|cornerright|end|thin|thincorner|step|stepcorner|head|headcorner)-[a-z0-9]+-(n|e|s|w)|bandedbrick-plain-[a-z0-9]+)";

  /// <summary>A cell of the smoke stack's base or pad.</summary>
  public const string StackBase = AnyBrick;

  /// <summary>A side opening of the smoke stack's base: a brick of <see cref="StackBase"/>, or a brick flue.</summary>
  public const string StackSide =
    "*:@(claybricks-(good-fire|clinkerrough)|refractorybricks-good-.*|brickcourse-.*|bandedbrick-("
    + BandedKinds
    + "|plain)-.*|hoopedbrick-("
    + HoopedKinds
    + ")-.*|flue-(straight|junction)-.*)";

  /// <summary>The cells of <see cref="PuddlingRing"/> in fire brick or a refractory tier.</summary>
  public const string PuddlingRingOpen =
    "*:@((hoopedbrick|bandedbrick)-(thin|thincorner)-("
    + ChimneyBricks.RingOpen
    + ")-(n|e|s|w))";

  /// <summary>The bore of the puddling chimney's lowest ring course: open, or an upright flue block of any
  /// brick.</summary>
  public const string PuddlingFootBore = "*:@(air|flue-straight-[a-z0-9]+-ud)";

  /// <summary>Any brick laid as a block: vanilla's brick courses, fire brick, clinker and refractory brick, and
  /// every banded and hooped brick.</summary>
  public const string AnyLaidBrick =
    "*:@(claybricks-(good-fire|clinkerrough)|refractorybricks-good-.*|brickcourse-.*|bandedbrick-.*|hoopedbrick-.*)";

  /// <summary>The puddling furnace's cell at hand height in front of its stack: the damper's pull, facing any
  /// side.</summary>
  public const string PuddlingPull = "iiex:furnace-puddlingpull-*";

  /// <summary>A cell of the puddling furnace's stack foot in any common brick or a refractory one: the laid brick, that brick banded or hooped, or the stack foot block turned from it.</summary>
  public const string StackFootBrick =
    "*:@(claybricks-good-fire|brickcourse-(four|eight)-(header|headero|soldier|soldiero|running|runningo|runningl|runningr)-(black|brown|cream|gray|orange|red|tan|clinker)|refractorybricks-good-tier[123]|furnace-stackfoot[a-z]*-[nesw]-[a-z]+-(fire|black|brown|cream|gray|orange|red|tan|clinker|tier[123])|"
    + StrappedFoot
    + ")";

  /// <summary>A wall cell of the puddling furnace's stack foot: <see cref="StackFootBrick"/> or the lined brick, bare, banded or hooped.</summary>
  public const string StackFootWall =
    "*:@(claybricks-good-fire|brickcourse-(four|eight)-(header|headero|soldier|soldiero|running|runningo|runningl|runningr)-(black|brown|cream|gray|orange|red|tan|clinker)|refractorybricks-good-tier[123]|furnace-stackfoot[a-z]*-[nesw]-[a-z]+-(fire|black|brown|cream|gray|orange|red|tan|clinker|tier[123])|"
    + StrappedFoot
    + "|(bandedbrick-lined|bandedbrick-linedface|hoopedbrick-linedface)-(fire|black|brown|cream|gray|orange|red|tan|clinker)-[nesw])";

  /// <summary>A floor cell of the puddling furnace's stack foot, under the throat and the bore: the laid brick of <see cref="StackFootBrick"/>, that brick lined on top, or the stack foot block turned from a refractory one.</summary>
  public const string StackFootFloor =
    "*:@(claybricks-good-fire|brickcourse-(four|eight)-(header|headero|soldier|soldiero|running|runningo|runningl|runningr)-(black|brown|cream|gray|orange|red|tan|clinker)|refractorybricks-good-tier[123]|furnace-stackfoot[a-z]*-[nesw]-[a-z]+-tier[123]|"
    + StrappedFoot
    + "|bandedbrick-linedtop-(fire|black|brown|cream|gray|orange|red|tan|clinker)-[nesw])";

  #endregion

  #region Calcining kiln cells

  private const string Sides = "(n|e|s|w)";

  /// <summary>The block a vanilla brick is laid as, a regex alternative.</summary>
  /// <param name="brick">An element of <see cref="Structures.Furnaces.Brickwork.BandedBrick.Bricks"/>.</param>
  private static string Laid(string brick) =>
    brick switch {
      "tier1" or "tier2" or "tier3" => $"refractorybricks-good-{brick}",
      "fire" => "claybricks-good-fire",
      "clinkerrough" => "claybricks-clinkerrough",
      _ =>
        $"brickcourse-(four|eight)-(header|headero|soldier|soldiero|running|runningo|runningl|runningr)-{brick}",
    };

  /// <summary>A cell of the calcining kiln's plain masonry, the pillar: the brick as laid, bare, banded or hooped.</summary>
  /// <param name="brick">The core's brick, an element of <see cref="Structures.Furnaces.Brickwork.BandedBrick.Bricks"/>.</param>
  public static string KilnPlain(string brick) =>
    $"*:@({Laid(brick)}|bandedbrick-plain-{brick}|bandedbrick-({BandedKinds})-{brick}-{Sides}|hoopedbrick-({HoopedKinds})-{brick}-{Sides})";

  /// <summary>A cell of the calcining kiln's banded layers: the brick of the core, banded on the faces that show outside, or banded plain.</summary>
  /// <param name="brick">The core's brick, an element of <see cref="Structures.Furnaces.Brickwork.BandedBrick.Bricks"/>.</param>
  public static string KilnBanded(string brick) =>
    $"*:@(bandedbrick-plain-{brick}|bandedbrick-(face|corner|end)-{brick}-{Sides})";

  /// <summary>A cell of the calcining kiln's thin hooped ring: the brick of the core, thin hooped on the faces that show outside, or thin hooped plain.</summary>
  /// <param name="brick">The core's brick, an element of <see cref="Structures.Furnaces.Brickwork.HoopedBrick.Bricks"/>.</param>
  public static string KilnHooped(string brick) =>
    $"*:@(hoopedbrick-thinplain-{brick}-n|hoopedbrick-(thin|thincorner|thinplain)-{brick}-{Sides})";

  #endregion

  #region Pipe fittings

  /// <summary>A cast or riveted straight pipe passthrough, plain or banded, any brick and axis. Admits every brick, unlike
  /// <see cref="PipePassthroughFire"/>.</summary>
  public const string PipePassthroughAny =
    "*:@(pipe-(cast|riveted)-(passthrough|passthroughbanded)-(fire|black|brown|cream|gray|orange|red|tan)-(ns|we|ud|ns-n|ns-s|we-e|we-w|ud-n|ud-e|ud-s|ud-w))";

  /// <summary>A cast-tier straight fire-brick pipe passthrough: <c>iiex:pipe-cast-passthrough-fire-*</c>. A
  /// boiler's shell penetration, where the brick grade is part of the setting.</summary>
  public const string PipePassthroughFire = "iiex:pipe-cast-passthrough-fire-*";

  /// <summary>An upward fire-brick pipe passthrough bend:
  /// <c>iiex:pipe-cast-passthroughbend-fire-u*</c>. <c>passthroughbend</c> is one word, not
  /// dash-separated.</summary>
  public const string PipePassthroughBendFireUp =
    "iiex:pipe-cast-passthroughbend-fire-u*";

  #endregion
}
