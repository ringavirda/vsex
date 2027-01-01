using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Blocks;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Definitions;

/// <summary>Typed builder for the <c>ExRightClickConstructable</c> behavior's <c>stages</c> table.</summary>
public sealed class ConstructionStages {
  private readonly JArray _stages = new();
  private readonly HashSet<string> _stored = new(StringComparer.Ordinal);
  private readonly List<string> _placed = [];
  private float? _brokenDropsRatio;
  private string[]? _brokenDropsLost;
  private bool? _gatesProduction;
  private JObject? _paidTextures;
  private JObject? _gone;
  private string[]? _numbered;
  private JArray? _refits;
  private readonly int _first;

  /// <summary>An empty list.</summary>
  public ConstructionStages() { }

  internal ConstructionStages(int first) => _first = first;

  /// <summary>Appends one build stage configured through <paramref name="configure"/>. Stage order
  /// is the build order.</summary>
  /// <remarks>The stage's <see cref="ConstructionStage.RequireMetalPlate"/>,
  /// <see cref="ConstructionStage.RequireMetalRod"/> and
  /// <see cref="ConstructionStage.RequireMetalNails"/> take the metal an earlier paid stage stored,
  /// so the first paid stage asking for metal picks the construction's one metal.</remarks>
  public ConstructionStages Stage(Action<ConstructionStage> configure) {
    var stage = new ConstructionStage(
      _first + _stages.Count == 0 ? [] : [.. _stored],
      _first + _stages.Count
    );
    configure(stage);
    JObject built = stage.Build();
    if (_first + _stages.Count > 0 && built["requireStacks"] is JArray required)
      foreach (JToken ingredient in required)
        if (
          (string?)(ingredient["storeAs"] ?? ingredient["storeWildCard"]) is { } key
        )
          _stored.Add(key);
    _stages.Add(built);
    return this;
  }

  /// <summary>Appends one build stage under <paramref name="name"/>, by which the block's layout file refers
  /// to it: the elements it draws and the boxes that stand from it on are the layout's.</summary>
  /// <param name="name">The stage's name, unique in the construction. Written to <c>name</c>.</param>
  /// <param name="configure">Configures the stage as <see cref="Stage(Action{ConstructionStage})"/> does.</param>
  public ConstructionStages Stage(
    string name,
    Action<ConstructionStage> configure
  ) =>
    Stage(stage => {
      stage.Named(name);
      configure(stage);
    });

  /// <summary>Declares <paramref name="key"/> as a variant the placement stores through
  /// <see cref="Blocks.ExRightClickConstructable.StoreVariant"/>, so every stage may take it as
  /// <c>{key}</c> and the stage check reads it as stored before stage 1. Writes the top-level
  /// <c>placedKeys</c>.</summary>
  /// <param name="key">The stored key, such as <c>brick</c>.</param>
  public ConstructionStages PlacedKey(string key) {
    _placed.Add(key);
    _stored.Add(key);
    return this;
  }

  /// <summary>Sets the top-level <c>brokenDropsRatio</c>.</summary>
  public ConstructionStages BrokenDropsRatio(float ratio) {
    _brokenDropsRatio = ratio;
    return this;
  }

  /// <summary>Sets the top-level <c>brokenDropsLost</c>: the codes returned at the
  /// <c>brokenDropsRatio</c> when the block breaks, each a wildcard with a domain
  /// (<c>game:clay-*</c>) matched against the resolved code of a returned stack. Every other stack
  /// returns whole. A list a mod registers with <see cref="ExRccSettings.RegisterBrokenDropsLost"/>
  /// replaces this one.</summary>
  /// <param name="codes">The lost codes.</param>
  public ConstructionStages BrokenDropsLost(params string[] codes) {
    _brokenDropsLost = codes;
    return this;
  }

  /// <summary>Sets the top-level <c>gatesProduction</c>. Default <c>true</c>.</summary>
  public ConstructionStages GatesProduction(bool gates) {
    _gatesProduction = gates;
    return this;
  }

  /// <summary>Binds <paramref name="textureCode"/>, a code the block's shape draws, to
  /// <paramref name="texture"/>, the name of another texture of the block with <c>{key}</c>
  /// placeholders filled from the variants the stages stored (<c>storeWildCard</c>): the bound faces
  /// draw in the variant the player paid. Writes the top-level <c>paidTextures</c>.</summary>
  /// <remarks>A stored code with a domain, as an any-of stores, fills its path alone:
  /// <c>game:burnedbrick-red</c> fills <c>burnedbrick-red</c>. A filled name the block does not list as a
  /// texture, or a key not stored yet, draws the
  /// code's own texture. A second call with the same code replaces the first.</remarks>
  /// <param name="textureCode">The texture code the shape's faces use, such as <c>common</c>.</param>
  /// <param name="texture">The block texture to draw, such as <c>common-{brick}</c>.</param>
  public ConstructionStages PaidTexture(string textureCode, string texture) {
    (_paidTextures ??= new JObject())[textureCode] = texture;
    return this;
  }

  /// <summary>Names a stage that has gone from the list: a part saved on it loads at
  /// <paramref name="readAs"/>, after what <paramref name="saves"/> declares is written into its saved tree.
  /// Writes the top-level <c>stagesGone</c>.</summary>
  /// <remarks>Only the name is matched, so a stage that keeps its name needs no row, and a new stage that
  /// means something else takes a new name. A tree saved with no stage name matches a row only through
  /// <see cref="Numbered"/>, and is otherwise read by its index. A row whose
  /// <paramref name="readAs"/> names no stage of the list changes nothing. A second call with the same
  /// <paramref name="stage"/> replaces the first.</remarks>
  /// <param name="stage">The old stage's name.</param>
  /// <param name="readAs">The name of the stage of the list it is read as.</param>
  /// <param name="saves">Declares the keys and marks of the row; null for the stage alone.</param>
  public ConstructionStages Gone(
    string stage,
    string readAs,
    Action<GoneStage>? saves = null
  ) {
    var row = new GoneStage();
    saves?.Invoke(row);
    (_gone ??= new JObject())[stage] = row.Build(readAs);
    return this;
  }

  /// <summary>Gives the stage list as it stood when trees were saved with a stage's number and no name, so that
  /// such a tree is read by the name its number had there, and then as a tree that names it. Writes the
  /// top-level <c>stagesNumbered</c>.</summary>
  /// <remarks>A number past the end of <paramref name="names"/> takes the last name, one below 0 the first. A
  /// tree that names its stage is not affected. Every stage of the list must have a name: one without saves no
  /// name, and its number would be read here on the next load. A second call replaces the first; a call with
  /// none leaves the tree to its index.</remarks>
  /// <param name="names">Every stage name of the old list, in its build order.</param>
  public ConstructionStages Numbered(params string[] names) {
    _numbered = names;
    return this;
  }

  /// <summary>Appends a refit the finished machine takes. Order counts: elements are added and removed
  /// base first, then refit by refit as declared.</summary>
  /// <param name="name">The full name, <c>domain:name</c>, unique on the block; the save keeps it.</param>
  /// <param name="slot">The slot of the machine it takes; a slot holds one refit.</param>
  /// <param name="diagram">The full item code of the diagram that marks it.</param>
  /// <param name="configure">Adds its stages, its need and whether it comes off.</param>
  /// <remarks>The rules of <see cref="ExRefit"/> are checked when the block entity initialises.</remarks>
  public ConstructionStages Refit(
    string name,
    string slot,
    string diagram,
    Action<ConstructionRefit> configure
  ) {
    var refit = new ConstructionRefit();
    configure(refit);
    JObject row = refit.Build();
    row["name"] = name;
    row["slot"] = slot;
    row["diagram"] = diagram;
    (_refits ??= []).Add(row);
    return this;
  }

  internal JObject Build() {
    var properties = new JObject { ["stages"] = _stages };
    if (_placed.Count > 0)
      properties["placedKeys"] = new JArray(_placed);
    if (_brokenDropsRatio.HasValue)
      properties["brokenDropsRatio"] = _brokenDropsRatio.Value;
    if (_brokenDropsLost != null)
      properties["brokenDropsLost"] = new JArray(_brokenDropsLost);
    if (_gatesProduction.HasValue)
      properties["gatesProduction"] = _gatesProduction.Value;
    if (_paidTextures != null)
      properties["paidTextures"] = _paidTextures;
    if (_gone != null)
      properties["stagesGone"] = _gone;
    if (_numbered != null)
      properties["stagesNumbered"] = new JArray(_numbered);
    if (_refits != null)
      properties["refits"] = _refits;
    return properties;
  }
}

/// <summary>Typed builder for one refit of
/// <see cref="ConstructionStages.Refit(string, string, string, Action{ConstructionRefit})"/>.</summary>
public sealed class ConstructionRefit {
  private readonly ConstructionStages _stages = new(1);
  private readonly JArray _opens = [];
  private readonly JArray _closes = [];
  private string? _need;
  private bool _comesOff;

  internal ConstructionRefit() { }

  /// <summary>Appends one paid stage; the first is stage 1. A stage reads only the variants the refit's
  /// own earlier stages stored, not those of the base build.</summary>
  /// <param name="configure">Configures the stage as
  /// <see cref="ConstructionStages.Stage(Action{ConstructionStage})"/> does.</param>
  public ConstructionRefit Stage(Action<ConstructionStage> configure) {
    _stages.Stage(configure);
    return this;
  }

  /// <summary>Appends one paid stage under <paramref name="name"/>, unique in the refit, by which the save
  /// keeps it.</summary>
  /// <param name="name">The stage's name.</param>
  /// <param name="configure">Configures the stage as
  /// <see cref="ConstructionStages.Stage(Action{ConstructionStage})"/> does.</param>
  public ConstructionRefit Stage(
    string name,
    Action<ConstructionStage> configure
  ) {
    _stages.Stage(name, configure);
    return this;
  }

  /// <summary>Names the refit that has to be complete first.</summary>
  /// <param name="refit">The full name of a refit declared before this one.</param>
  public ConstructionRefit Needs(string refit) {
    _need = refit;
    return this;
  }

  /// <summary>Keeps the port of a cell the machine holds without the refit shut until the refit's last
  /// stage is paid: <see cref="ExRefit.OpensPortsAt"/>.</summary>
  /// <param name="x">Cells east of the principal, north frame.</param>
  /// <param name="y">Cells above it.</param>
  /// <param name="z">Cells south of it.</param>
  public ConstructionRefit OpensPortAt(int x, int y, int z) {
    _opens.Add(Cell(x, y, z));
    return this;
  }

  /// <summary>Shuts the port of a cell when the refit's last stage is paid:
  /// <see cref="ExRefit.ClosesPortsAt"/>.</summary>
  /// <param name="x">Cells east of the principal, north frame.</param>
  /// <param name="y">Cells above it.</param>
  /// <param name="z">Cells south of it.</param>
  public ConstructionRefit ClosesPortAt(int x, int y, int z) {
    _closes.Add(Cell(x, y, z));
    return this;
  }

  private static JObject Cell(int x, int y, int z) =>
    new() {
      ["x"] = x,
      ["y"] = y,
      ["z"] = z,
    };

  /// <summary>Lets the refit come off once complete.</summary>
  public ConstructionRefit ComesOff() {
    _comesOff = true;
    return this;
  }

  internal JObject Build() {
    var row = new JObject { ["stages"] = _stages.Build()["stages"] };
    if (_need != null)
      row["need"] = _need;
    if (_comesOff)
      row["comesOff"] = true;
    if (_opens.Count > 0)
      row[ExRefit.OpensKey] = _opens;
    if (_closes.Count > 0)
      row[ExRefit.ClosesKey] = _closes;
    return row;
  }
}

/// <summary>What a row of <see cref="ConstructionStages.Gone"/> writes into the saved tree of a part that
/// stood on the old stage. The keys move first, all at once, then the paid values, then the marks.</summary>
public sealed class GoneStage {
  private readonly JObject _keys = new();
  private readonly JObject _paid = new();
  private readonly JObject _marks = new();
  private readonly JArray _flags = new();

  internal GoneStage() { }

  /// <summary>Writes an int the block entity saves itself.</summary>
  /// <param name="key">The entity's tree key.</param>
  /// <param name="value">The value written.</param>
  /// <returns>This row.</returns>
  public GoneStage Mark(string key, int value) {
    _marks[key] = value;
    return this;
  }

  /// <summary>Writes true into a bool the block entity saves itself. A bool key takes this and not
  /// <see cref="Mark"/>: <c>GetBool</c> reads a saved int as false.</summary>
  /// <param name="key">The entity's tree key.</param>
  /// <returns>This row.</returns>
  public GoneStage Flag(string key) {
    _flags.Add(key);
    return this;
  }

  /// <summary>Moves a stored variant under <c>wildcards</c> to another key, or drops it. Every old key of the
  /// row is read before one is written, so two may trade places.</summary>
  /// <param name="from">The key the old stage list stored; a tree without it moves nothing.</param>
  /// <param name="to">The key the list of now reads; null drops the value.</param>
  /// <returns>This row.</returns>
  public GoneStage Key(string from, string? to) {
    _keys[from] = to;
    return this;
  }

  /// <summary>Stores a variant under <c>wildcards</c>, as a paid stage would have.</summary>
  /// <param name="key">The stored key.</param>
  /// <param name="value">The stored text, such as the variant or the code a stage of the list reads.</param>
  /// <returns>This row.</returns>
  public GoneStage Paid(string key, string value) {
    _paid[key] = value;
    return this;
  }

  internal JObject Build(string readAs) {
    var row = new JObject { ["readAs"] = readAs };
    if (_keys.Count > 0)
      row["keys"] = _keys;
    if (_paid.Count > 0)
      row["paid"] = _paid;
    if (_marks.Count > 0)
      row["marks"] = _marks;
    if (_flags.Count > 0)
      row["flags"] = _flags;
    return row;
  }
}

/// <summary>One construction stage: the shape elements it adds/removes, the materials it requires and
/// optionally the tool it is worked with.</summary>
public sealed class ConstructionStage {
  private readonly JObject _stage = new();
  private readonly IReadOnlyCollection<string> _stored;
  private JArray? _requireStacks;
  private JArray? _returnStacks;
  private readonly int? _index;

  /// <summary>A stage that follows no paid stage storing a key.</summary>
  public ConstructionStage()
    : this([]) { }

  // stored: the keys (storeAs, else storeWildCard) earlier paid stages of the construction store.
  // index: the stage's place in its construction, named by an error; null for a stage built alone.
  internal ConstructionStage(
    IReadOnlyCollection<string> stored,
    int? index = null
  ) {
    _stored = stored;
    _index = index;
  }

  internal void Named(string name) => _stage["name"] = name;

  /// <summary>The shape elements this stage reveals. Sets <c>addElements</c>.</summary>
  public ConstructionStage AddElements(params string[] elements) {
    _stage["addElements"] = new JArray(elements);
    return this;
  }

  /// <summary>The shape elements this stage hides again. Sets <c>removeElements</c>.</summary>
  public ConstructionStage RemoveElements(params string[] elements) {
    _stage["removeElements"] = new JArray(elements);
    return this;
  }

  /// <summary>Makes this stage a fitting the construction can do without; see
  /// <see cref="ExConstructionStage.Optional"/>. A block whose optional stage is not its last, or is
  /// stage 0, is refused when it loads. Sets <c>optional</c>.</summary>
  public ConstructionStage Optional() {
    _stage["optional"] = true;
    return this;
  }

  /// <summary>Makes this stage the one whose payment turns the host's latched ports live; see
  /// <see cref="ExConstructionStage.OpensPorts"/>. Sets <c>opensPorts</c>.</summary>
  public ConstructionStage OpensPorts() {
    _stage["opensPorts"] = true;
    return this;
  }

  /// <summary>Gives the player <paramref name="quantity"/> of an item when this stage is built, after
  /// its requirements are taken. Sets <c>returnStacks</c>; accumulates across calls.</summary>
  /// <remarks>A stack the player's inventory cannot take falls at the block. A <c>{key}</c>
  /// placeholder in <paramref name="code"/> is filled from the variants earlier paid stages stored,
  /// and a stack whose key was never stored is not given. A creative player holding Ctrl is given
  /// nothing. The drops of a broken block leave out what the stage gave back.</remarks>
  /// <param name="code">Item code with a domain, <c>game:plank-{wood}</c> say.</param>
  /// <param name="quantity">Items given, 1 or more.</param>
  public ConstructionStage Returns(string code, int quantity) {
    var stack = new JObject {
      ["type"] = "item",
      ["code"] = code,
      ["quantity"] = quantity,
    };
    _returnStacks ??= new JArray();
    _returnStacks.Add(stack);
    _stage["returnStacks"] = _returnStacks;
    return this;
  }

  /// <summary>Makes this stage a tool stage: a click with <paramref name="tool"/> in the main hand pays
  /// it, takes the materials and wears the tool once. Sets <c>tool</c>, <c>offHandTool</c> and
  /// <c>sound</c>.</summary>
  /// <param name="tool">Item code the main-hand stack must match, wildcards allowed.</param>
  /// <param name="offHand">Item code the off-hand stack must match, wildcards allowed; null for the
  /// default, any hammer when <paramref name="tool"/> is a chisel and nothing otherwise.</param>
  /// <param name="sound">Asset path of the sound played when the stage is paid; null for the tool's
  /// default.</param>
  /// <exception cref="InvalidOperationException">The stage already names a tool.</exception>
  public ConstructionStage Tool(
    string tool,
    string? offHand = null,
    string? sound = null
  ) {
    if (_stage["tool"] != null)
      throw new InvalidOperationException(
        $"{(_index is { } at ? $"Stage {at}" : "A stage")} names one tool; "
          + $"'{(string?)_stage["tool"]}' is set and '{tool}' follows."
      );
    _stage["tool"] = tool;
    if (offHand != null)
      _stage["offHandTool"] = offHand;
    if (sound != null)
      _stage["sound"] = sound;
    return this;
  }

  /// <summary>Requires <paramref name="quantity"/> of an ingredient to advance this stage.
  /// Accumulates across calls.</summary>
  public ConstructionStage Require(
    string code,
    int quantity,
    string? name,
    string type,
    string? storeWildCard,
    string[]? allowedVariants
  ) =>
    Require(
      code,
      quantity,
      name,
      type,
      storeWildCard,
      allowedVariants,
      null,
      false
    );

  /// <summary>The overload mods built against exlib 0.9 call.</summary>
  [EditorBrowsable(EditorBrowsableState.Never)]
  public ConstructionStage Require(
    string code,
    int quantity,
    string? name,
    string type,
    string? storeWildCard,
    string[]? allowedVariants,
    string? storeAs
  ) =>
    Require(
      code,
      quantity,
      name,
      type,
      storeWildCard,
      allowedVariants,
      storeAs,
      false
    );

  /// <summary>Requires <paramref name="quantity"/> of an ingredient to advance this stage.
  /// Accumulates across calls.</summary>
  /// <param name="storeAs">The key the variant read from the paid stack's
  /// <paramref name="storeWildCard"/> group is stored under for later <c>{key}</c> stages and
  /// drops. Needed when that group and the key differ, as when a block's own variant group has the
  /// paid item's group name; null stores it under <paramref name="storeWildCard"/>.</param>
  /// <param name="spent">Whether the work uses the material up, as clay and mortar: a refit's stage taken back
  /// does not give it.</param>
  public ConstructionStage Require(
    string code,
    int quantity,
    string? name = null,
    string type = "item",
    string? storeWildCard = null,
    string[]? allowedVariants = null,
    string? storeAs = null,
    bool spent = false
  ) {
    var ingredient = new JObject {
      ["type"] = type,
      ["code"] = code,
      ["quantity"] = quantity,
    };
    if (name != null)
      ingredient["name"] = name;
    if (allowedVariants != null)
      ingredient["allowedVariants"] = new JArray(allowedVariants);
    if (storeWildCard != null)
      ingredient["storeWildCard"] = storeWildCard;
    if (storeAs != null)
      ingredient["storeAs"] = storeAs;
    if (spent)
      ingredient["spent"] = true;

    _requireStacks ??= new JArray();
    _requireStacks.Add(ingredient);
    _stage["requireStacks"] = _requireStacks;
    return this;
  }

  /// <summary>Refuses, in the ingredient last required, each of <paramref name="variants"/> of its
  /// wildcard. Writes the ingredient's <c>skipVariants</c>; a later call replaces the list.</summary>
  /// <param name="variants">The refused values of the <c>*</c>, each whole.</param>
  /// <returns>This stage.</returns>
  /// <exception cref="InvalidOperationException">The stage has required nothing yet.</exception>
  public ConstructionStage Skipping(params string[] variants) {
    JToken last =
      _requireStacks?.Last
      ?? throw new InvalidOperationException(
        "Skipping follows the Require it narrows."
      );
    last["skipVariants"] = new JArray(variants);
    // The stage may hold a copy of the list, not the list itself.
    _stage["requireStacks"] = _requireStacks;
    return this;
  }

  /// <summary>Names the code the ingredient last required asked alone before it took an any-of, given back when
  /// a stage paid then is broken. Writes the ingredient's <c>formerCode</c>.</summary>
  /// <param name="code">The whole code with its domain.</param>
  /// <returns>This stage.</returns>
  /// <exception cref="InvalidOperationException">The stage has required nothing yet.</exception>
  public ConstructionStage Formerly(string code) {
    JToken last =
      _requireStacks?.Last
      ?? throw new InvalidOperationException(
        "Formerly follows the RequireAnyOf it completes."
      );
    last["formerCode"] = code;
    // The stage may hold a copy of the list, not the list itself.
    _stage["requireStacks"] = _requireStacks;
    return this;
  }

  /// <summary>Requires <paramref name="quantity"/> of one ingredient any one of
  /// <paramref name="codes"/> pays, across item families. The paid code is stored whole under
  /// <paramref name="storeAs"/> for the refund; see <see cref="AnyOfCode"/> for the JSON
  /// form.</summary>
  /// <param name="codes">The alternatives, each with its domain; see <see cref="AnyOfCode"/>.</param>
  /// <param name="quantity">Items needed, 1 or more.</param>
  /// <param name="name">The lang key or text that names the ingredient in help and lists.</param>
  /// <param name="type"><c>item</c> or <c>block</c>, the class of every alternative.</param>
  /// <param name="storeAs">The key the paid code is stored under; null names one from the stage and
  /// ingredient position. Once stored, an any-of ingredient of a later stage with this key asks the stored
  /// code alone, so stages may share a key when they list the same <paramref name="codes"/> in the same
  /// order.</param>
  public ConstructionStage RequireAnyOf(
    string[] codes,
    int quantity,
    string? name = null,
    string type = "item",
    string? storeAs = null
  ) =>
    Require(
      AnyOfCode(codes),
      quantity,
      name,
      type,
      storeAs: storeAs ?? $"anyof{_index ?? 0}_{_requireStacks?.Count ?? 0}"
    );

  /// <summary>The ingredient <c>code</c> that matches any one of <paramref name="codes"/>: vanilla's
  /// regex form, <c>@</c> then a pattern over the whole code with its domain. A JSON ingredient
  /// writes the same <c>@(game:a|game:b-.*)</c> and carries a <c>storeAs</c>.</summary>
  /// <param name="codes">The alternatives, each <c>domain:path</c>; a <c>*</c> in a path spans any
  /// text and every other character is literal.</param>
  /// <exception cref="ArgumentException"><paramref name="codes"/> is empty.</exception>
  public static string AnyOfCode(params string[] codes) {
    if (codes.Length == 0)
      throw new ArgumentException(
        "An any-of ingredient needs a code.",
        nameof(codes)
      );
    return "@("
      + string.Join(
        "|",
        codes.Select(c => Regex.Escape(c).Replace(@"\*", ".*"))
      )
      + ")";
  }

  /// <summary>Requires iron or steel metal plate: of the metal an earlier paid stage stored, or
  /// either, storing the one paid as <c>metal</c>.</summary>
  public ConstructionStage RequireMetalPlate(string domain, int quantity) =>
    RequireMetal(domain, "metalplate-*", "metalplate", quantity);

  /// <summary>Requires iron or steel nails and strips: of the metal an earlier paid stage stored,
  /// or either, storing the one paid as <c>metal</c>.</summary>
  public ConstructionStage RequireMetalNails(string domain, int quantity) =>
    RequireMetal(domain, "metalnailsandstrips-*", "nailsandstrips", quantity);

  /// <summary>Requires rivets.</summary>
  public ConstructionStage RequireRivets(
    string domain,
    string rivetCode,
    int quantity
  ) => Require(rivetCode, quantity, $"{domain}:rcc-ingredient-rivet");

  /// <summary>Requires an iron or steel metal rod: of the metal an earlier paid stage stored, or
  /// either, storing the one paid as <c>metal</c>.</summary>
  public ConstructionStage RequireMetalRod(string domain, int quantity) =>
    RequireMetal(domain, "rod-*", "rod", quantity);

  // Vanilla keeps one value per key and refunds every storing ingredient at the last one stored.
  private ConstructionStage RequireMetal(
    string domain,
    string code,
    string kind,
    int quantity
  ) =>
    _stored.Contains(Metal)
      ? Require(
        code.Replace("*", "{" + Metal + "}"),
        quantity,
        $"{domain}:rcc-ingredient-{kind}"
      )
      : Require(
        code,
        quantity,
        $"{domain}:rcc-ingredient-{kind}",
        storeWildCard: Metal,
        allowedVariants: ["iron", "steel"]
      );

  private const string Metal = "metal";

  internal JObject Build() => _stage;
}
