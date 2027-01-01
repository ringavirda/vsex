// exlib's right-click construction subsystem.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace ExpandedLib.Blocks;

/// <summary>One construction stage: shape elements it adds/removes and the materials it needs, and
/// optionally the tools in hand for the click that pays it.</summary>
public class ExConstructionStage {
  /// <summary>The stage's name, unique in its construction, by which the block's layout refers to it and
  /// the save keeps the built stage; null for none, and the save then keeps the index alone.</summary>
  public string? Name;

  public string[]? AddElements;
  public string[]? RemoveElements;
  public ExConstructionIngredient[]? RequireStacks;

  /// <summary>The materials given to the player when this stage is built, after its
  /// <see cref="RequireStacks"/> are taken; null or empty for none.</summary>
  /// <remarks>A stack the player's inventory cannot take falls at the block. A stored wildcard fills a
  /// <c>{key}</c> placeholder as in <see cref="RequireStacks"/>; a stack whose key was never stored
  /// is not given. A creative player holding Ctrl is given nothing. The drops of a broken block leave
  /// out what a built stage gave back.</remarks>
  public ExConstructionIngredient[]? ReturnStacks;

  public string ActionLangCode = "rollers-construct";

  /// <summary>Item code the main-hand stack must match, wildcards allowed (<c>game:hammer-*</c>); null
  /// for a stage paid with any hand. The click pays the stage and wears the tool once.</summary>
  public string? Tool;

  /// <summary>Item code the off-hand stack must match, wildcards allowed; null for the default: any
  /// hammer when <see cref="Tool"/> is a chisel, otherwise nothing.</summary>
  public string? OffHandTool;

  /// <summary>Asset path of the sound played when the stage is paid with <see cref="Tool"/>; null for
  /// the material's place sound on a stage that takes material, and for the tool's
  /// <see cref="CraftToolDefault"/> on one that takes none or none with a place sound.</summary>
  public string? Sound;

  /// <summary>A fitting the construction can do without: the block info and the help never ask for it,
  /// and it is paid as any other stage. Only the last stage takes it, never stage 0. Until it is paid,
  /// <see cref="ExRightClickConstructable.IsComplete"/> stays false.</summary>
  public bool Optional;

  /// <summary>The stage whose payment turns the host's latched ports live. Paying it bills one
  /// key per unkeyed fixed shaft end those ports meet; a creative player is never billed and the
  /// ends record free.</summary>
  public bool OpensPorts;

  [JsonExtensionData]
  internal Dictionary<string, JToken>? Unread;
}

/// <summary>A required material for a stage; <see cref="StoreWildCard"/> records the chosen
/// variant so later stages and drops resolve to the same one.</summary>
public class ExConstructionIngredient : CraftingRecipeIngredient {
  /// <summary>The variant group of the paid stack that is read as the chosen variant, and the key
  /// it is stored under unless <see cref="StoreAs"/> names another.</summary>
  public string? StoreWildCard;

  /// <summary>The key the chosen variant is stored under, for a <c>{key}</c> in later stages and
  /// drops. Needed when the paid stack's variant group and the key differ; null stores it under
  /// <see cref="StoreWildCard"/>.</summary>
  public string? StoreAs;

  /// <summary>Whether the material is used up by the work, as clay and mortar are: a refit's stage taken
  /// back does not give it. A broken machine's drops do not ask it.</summary>
  public bool Spent;

  /// <summary>The one code the stage asked before it took an any-of, which a broken machine gives back for a
  /// stage whose paid code was never stored; null gives nothing back for such a stage. Read on an any-of
  /// alone.</summary>
  public string? FormerCode;

  internal string? StoredKey => StoreAs ?? StoreWildCard;

  /// <summary>The one variant of <see cref="StoreWildCard"/> a stack must have, that of an earlier stage
  /// storing the same key; null for any.</summary>
  internal string? Bound;

  /// <summary>Whether <see cref="CraftingRecipeIngredient.Code"/> is an any-of pattern: <c>@</c>
  /// then a regex over the whole code with its domain, <c>@(game:a|game:b-.*)</c>, as vanilla's
  /// <c>WildcardUtil</c> reads it. Such an ingredient is paid by any one code the pattern matches
  /// and stores the paid code whole under <see cref="StoreAs"/>.</summary>
  internal bool IsAnyOf => Code?.ToString().StartsWith('@') == true;

  /// <summary>Whether <paramref name="stack"/> satisfies the ingredient, an any-of pattern
  /// included.</summary>
  internal bool Accepts(ItemStack stack, bool checkStackSize = true) =>
    !IsAnyOf
      ? base.SatisfiesAsIngredient(stack, checkStackSize)
        && !OutrunsVariant(stack)
        && (
          Bound == null
          || (stack.Collectible.Variant?[StoreWildCard] ?? "") == Bound
        )
      : stack?.Collectible != null
        && Type == stack.Class
        && WildcardUtil.Match(
          Code!.ToString(),
          stack.Collectible.Code.ToString()
        )
        && (!checkStackSize || stack.StackSize >= Quantity);

  // With no allowedVariants, a stored wildcard stops at the stored variant: `sand-*` storing `rock`
  // refuses the layer block `sand-granite-3`.
  private bool OutrunsVariant(ItemStack stack) =>
    StoreWildCard != null
    && AllowedVariants == null
    && MatchesByPattern
    && stack.Collectible.Variant?[StoreWildCard] is { } variant
    && WildcardUtil
      .GetWildcardValue(Code, stack.Collectible.Code)
      ?.StartsWith(variant + "-", StringComparison.Ordinal) == true;

  public override ExConstructionIngredient Clone() {
    ExConstructionIngredient result = new();
    CloneTo(result);
    return result;
  }

  protected override void CloneTo(object cloneTo) {
    base.CloneTo(cloneTo);
    if (cloneTo is ExConstructionIngredient ingredient) {
      ingredient.StoreWildCard = StoreWildCard;
      ingredient.StoreAs = StoreAs;
      ingredient.Spent = Spent;
      ingredient.FormerCode = FormerCode;
      ingredient.Bound = Bound;
    }
  }

  public override bool SatisfiesAsIngredient(
    ItemStack inputStack,
    bool checkStackSize = true
  ) => Accepts(inputStack, checkStackSize);

  internal bool MatchesByPattern =>
    IsAnyOf || MatchingType != EnumRecipeMatchType.Exact;

  // Fills the {key} placeholders; an any-of whose own key is stored asks the stored code alone.
  internal void Fill(IReadOnlyDictionary<string, string> stored) {
    foreach ((string key, string value) in stored)
      FillPlaceHolder(key, value);
    if (
      IsAnyOf
      && StoredKey != null
      && stored.TryGetValue(StoredKey, out string? code)
    )
      Code = new AssetLocation(code);
  }
}

/// <summary>The per-block construction state and logic behind <see cref="ExRightClickConstructable"/>:
/// which stage is built, which variants the paid stages stored, and the stage payment. A creative
/// player holding Ctrl pays nothing and stores <c>wood</c> as oak and <c>metal</c> as iron, and any
/// other key as its ingredient's first allowed variant, or with no <c>allowedVariants</c> the variant of
/// the first loaded collectible the ingredient takes; a key with neither stores nothing.</summary>
public class ExRightClickConstruction {
  public ExConstructionStage[] Stages = Array.Empty<ExConstructionStage>();
  public int CurrentCompletedStage;
  public Dictionary<string, string> StoredWildCards = new();

  private ICoreAPI api = null!;
  private string codeForErrorLogging = "";
  private Func<Vec3d>? positionForSound;

  // The stage name read before a table was bound; null once a table has resolved it.
  private string? savedStageName;

  // The stages a creative player built without paying.
  private readonly HashSet<int> freeStages = [];

  /// <summary>Extra ingredients a stage bills beside its <see cref="ExConstructionStage.RequireStacks"/>,
  /// asked for the next stage on every payment, info and help; null or an empty answer bills nothing.
  /// A missing extra refuses the stage as a missing material does.</summary>
  internal System.Func<
    ExConstructionStage,
    ExConstructionIngredient[]
  >? ExtraStacks;

  /// <summary>What the last payment that took materials gave for <see cref="ExtraStacks"/>, one stack per slot
  /// taken from; empty after a creative one.</summary>
  internal List<ItemStack> PaidExtras { get; } = [];

  /// <summary>Binds the stage table and the api; a paid stage then plays no sound.</summary>
  /// <param name="stages">The stages, or null for none.</param>
  /// <param name="api">The api whose world resolves ingredients.</param>
  /// <param name="codeForErrorLogging">Names this construction in resolve warnings.</param>
  public void LateInit(
    ExConstructionStage[]? stages,
    ICoreAPI api,
    string codeForErrorLogging
  ) => LateInit(stages, api, null, codeForErrorLogging);

  /// <summary>Binds the stage table and the api; a paid stage plays the sound of the first
  /// material taken at <paramref name="positionForSound"/>.</summary>
  /// <param name="stages">The stages, or null for none.</param>
  /// <param name="api">The api whose world resolves ingredients.</param>
  /// <param name="positionForSound">The world position a paid stage's sound plays at; null plays
  /// none.</param>
  /// <param name="codeForErrorLogging">Names this construction in resolve warnings.</param>
  /// <remarks>A stage name read by <see cref="FromTreeAttributes"/> sets
  /// <see cref="CurrentCompletedStage"/> to the stage of that name. Without one, or with a name no stage
  /// has, a <see cref="CurrentCompletedStage"/> past the last stage, from a save made under a longer
  /// table, is set to the last stage and logged as a warning.</remarks>
  /// <exception cref="InvalidOperationException">A tool step names no tool or takes below one hit, or
  /// an <see cref="ExConstructionStage.Optional"/> stage is stage 0 or not the last.</exception>
  public void LateInit(
    ExConstructionStage[]? stages,
    ICoreAPI api,
    Func<Vec3d>? positionForSound,
    string codeForErrorLogging
  ) {
    Stages = stages ?? Array.Empty<ExConstructionStage>();
    this.api = api;
    this.codeForErrorLogging = codeForErrorLogging;
    this.positionForSound = positionForSound;
    for (int i = 0; i < Stages.Length; i++)
      if (Stages[i].Optional && (i == 0 || i != Stages.Length - 1))
        throw new InvalidOperationException(
          $"{codeForErrorLogging}: stage {i} is optional, only the last stage after stage 0 can be."
        );
    for (int i = 0; i < Stages.Length; i++) {
      ExConstructionStage stage = Stages[i];
      if (stage.Tool == "" || stage.OffHandTool == "")
        throw new InvalidOperationException(
          $"{codeForErrorLogging}: stage {i} names an empty "
            + (stage.Tool == "" ? "tool" : "offHandTool")
            + ", a stage names the item code or leaves the key out."
        );
      if (stage.Tool == null && stage.OffHandTool != null)
        api.Logger.Error(
          $"{codeForErrorLogging}: stage {i} sets offHandTool '{stage.OffHandTool}' with no tool, so nothing reads it."
        );
      foreach (
        (string key, string? pattern) in new[]
        {
          ("tool", stage.Tool),
          ("offHandTool", stage.OffHandTool),
        }
      )
        if (pattern != null && ToolCollectibles(pattern).Length == 0)
          api.Logger.Error(
            $"{codeForErrorLogging}: stage {i} {key} '{pattern}' matches no item."
          );
      if (stage.Unread is { } unread)
        foreach (string key in new[] { "steps", "hits" })
          if (unread.ContainsKey(key))
            api.Logger.Error(
              $"{codeForErrorLogging}: stage {i} sets '{key}', which is no longer read: "
                + "a stage is paid by one click with one 'tool' and one 'offHandTool'."
            );
    }
    ResolveStage();
  }

  // The saved name's stage, else the index as clamped. Keeps both as read while no table is bound.
  private void ResolveStage() {
    if (Stages.Length == 0)
      return;
    int named =
      savedStageName == null
        ? -1
        : Array.FindIndex(Stages, stage => stage.Name == savedStageName);
    savedStageName = null;
    if (named >= 0)
      CurrentCompletedStage = named;
    else
      ClampStage();
  }

  // A stage read past the end of the table is the last one built; below 0 is stage 0.
  private void ClampStage() {
    int read = CurrentCompletedStage;
    CurrentCompletedStage = Math.Clamp(read, 0, Stages.Length - 1);
    if (read > CurrentCompletedStage)
      api?.Logger.Warning(
        $"{codeForErrorLogging}: saved stage {read} is past the last stage {CurrentCompletedStage}, read as the last."
      );
  }

  internal bool NextStageOpensPorts =>
    CurrentCompletedStage < Stages.Length - 1
    && Stages[CurrentCompletedStage + 1].OpensPorts;

  private void BuildStage() => CurrentCompletedStage++;

  private void GiveReturns(EntityAgent byEntity) {
    if (
      CreativeInstant(byEntity)
      || (byEntity as EntityPlayer)?.Player is not { } player
    )
      return;
    Give(player, ResolveReturns(CurrentCompletedStage));
  }

  private void Give(IPlayer player, IEnumerable<ItemStack> stacks) {
    foreach (ItemStack stack in stacks)
      api.World.GiveOrDrop(
        player,
        stack,
        positionForSound?.Invoke() ?? player.Entity.Pos.XYZ,
        true
      );
  }

  // Stacks of stage's returnStacks with the stored wildcards filled; one that does not resolve is
  // left out.
  private List<ItemStack> ResolveReturns(int stage) {
    var list = new List<ItemStack>();
    foreach (var ingredient in Stages[stage].ReturnStacks ?? []) {
      var resolved = ingredient.Clone();
      foreach (var wc in StoredWildCards)
        resolved.FillPlaceHolder(wc.Key, wc.Value);
      if (
        resolved.Resolve(
          api.World,
          $"Return stack for construction stage {stage} on {codeForErrorLogging}"
        )
        && resolved.ResolvedItemStack != null
      )
        list.Add(resolved.ResolvedItemStack.Clone());
    }
    return list;
  }

  private static bool CreativeInstant(EntityAgent byEntity) =>
    (byEntity as EntityPlayer)?.Player is { } player
    && player.WorldData.CurrentGameMode == EnumGameMode.Creative
    && byEntity.Controls.CtrlKey;

  /// <summary>Pays the next stage by a click: the tool the stage names in the main hand, the off-hand
  /// tool it wants, then the materials from the hotbar, the held slot first, checked in that order. A
  /// paid stage wears the main-hand tool by one roll on the server and plays its sound. A creative player
  /// holding Ctrl needs no tool and no materials, wears nothing and plays nothing.</summary>
  /// <remarks>The sound is the stage's own; without one, a stage that takes material plays the place
  /// sound of the first material that has one (its own, else its <see cref="CraftPlaceDefault"/>).
  /// A stage that takes none, or none with a place sound, plays the tool's default sound, and one
  /// that names no tool plays vanilla's build sound. The off-hand tool is
  /// <see cref="ExConstructionStage.OffHandTool"/>; a stage whose tool is a chisel and names none wants
  /// any hammer there. The off-hand tool wears nothing. On a client a
  /// refusal shows the player the tool or the material that is missing; on the server it shows
  /// nothing.</remarks>
  /// <param name="byEntity">The player's entity.</param>
  /// <param name="handslot">The main-hand slot.</param>
  /// <returns>False when construction is complete, the main hand or the off hand does not hold what
  /// the stage names, or the hotbar lacks a material; nothing is taken then.</returns>
  public bool OnInteract(EntityAgent byEntity, ItemSlot handslot) {
    if (CurrentCompletedStage >= Stages.Length - 1)
      return false;
    ExConstructionStage stage = Stages[CurrentCompletedStage + 1];
    bool instant = CreativeInstant(byEntity);
    if (!instant && !HoldsTools(stage, byEntity, handslot))
      return false;
    if (!TryConsumeIngredients(byEntity, handslot, out List<ItemStack> taken))
      return false;
    if (!instant)
      WorkTool(stage, byEntity, handslot, taken);
    BuildStage();
    if (instant)
      freeStages.Add(CurrentCompletedStage);
    else
      freeStages.Remove(CurrentCompletedStage);
    GiveReturns(byEntity);
    return true;
  }

  private void WorkTool(
    ExConstructionStage stage,
    EntityAgent byEntity,
    ItemSlot handslot,
    List<ItemStack> taken
  ) {
    if (
      PaidSound(stage, handslot.Itemstack?.Collectible.Code.ToString(), taken)
        is { } sound
      && positionForSound?.Invoke() is { } at
    )
      MachineSound.Play(
        api.World,
        sound,
        at.X,
        at.Y,
        at.Z,
        (byEntity as EntityPlayer)?.Player
      );
    if (stage.Tool != null && api.Side == EnumAppSide.Server)
      CraftToolWear.Apply(handslot, api.World.Rand);
  }

  /// <summary>Takes the last built stage back: wears and sounds its tool as the payment does, forgets the
  /// variants no stage left stores, and gives its materials but the <see cref="ExConstructionIngredient.Spent"/>
  /// ones to <paramref name="player"/>, what the inventory cannot take at the block; a creative player is
  /// given nothing. The tools are not asked. On the client only the sound plays.</summary>
  internal void TakeLastStage(IPlayer player) {
    ExConstructionStage stage = Stages[CurrentCompletedStage];
    WorkTool(stage, player.Entity, player.Entity.RightHandItemSlot, []);
    if (api.Side != EnumAppSide.Server)
      return;
    List<ItemStack> parts =
      player.WorldData.CurrentGameMode == EnumGameMode.Creative
        ? []
        : [.. PaidStacks(CurrentCompletedStage, false)];
    CurrentCompletedStage--;
    HashSet<string?> stored =
    [
      .. Stages
        .Take(CurrentCompletedStage + 1)
        .SelectMany(s => s.RequireStacks ?? [])
        .Select(i => i.StoredKey),
    ];
    foreach (string key in StoredWildCards.Keys.ToArray())
      if (!stored.Contains(key))
        StoredWildCards.Remove(key);
    Give(player, parts);
  }

  internal bool NextStageTakes(ItemStack held) {
    if (CurrentCompletedStage >= Stages.Length - 1)
      return false;
    ExConstructionStage stage = Stages[CurrentCompletedStage + 1];
    if (stage.RequireStacks == null)
      return false;
    foreach (ExConstructionIngredient required in stage.RequireStacks) {
      ExConstructionIngredient ingredient = Filled(required);
      if (
        (
          ingredient.Resolve(
            api.World,
            $"Held stack check on {codeForErrorLogging}"
          ) || ingredient.MatchesByPattern
        ) && ingredient.Accepts(held, false)
      )
        return true;
    }
    return false;
  }

  /// <summary>Whether the hands hold the tools <paramref name="stage"/> names; true when it names none. A
  /// client player is told what is missing unless <paramref name="tells"/> is false.</summary>
  internal bool HoldsTools(
    ExConstructionStage stage,
    EntityAgent byEntity,
    ItemSlot handslot,
    bool tells = true
  ) {
    if (stage.Tool == null)
      return true;
    if (!HoldsTool(stage.Tool, handslot)) {
      if (tells)
        RefuseTool(byEntity, stage.Tool);
      return false;
    }
    if (
      !WantsOffHand(stage, handslot.Itemstack.Collectible)
      || HoldsOffHand(stage.OffHandTool, byEntity)
    )
      return true;
    if (tells)
      RefuseOffHand(byEntity, stage.OffHandTool ?? HammerPattern);
    return false;
  }

  /// <summary>A copy of <paramref name="required"/> as the next stage asks it: its placeholders filled from
  /// the stored variants, and a wildcard whose key an earlier stage paid bound to that variant.</summary>
  internal ExConstructionIngredient Filled(ExConstructionIngredient required) {
    ExConstructionIngredient filled = required.Clone();
    filled.Fill(StoredWildCards);
    if (
      filled.StoreWildCard != null
      && !filled.IsAnyOf
      && IsPaid(filled.StoredKey!)
    )
      filled.Bound = StoredWildCards[filled.StoredKey!];
    return filled;
  }

  // A stored value alone does not tell: a creative payment stores wood and metal for keys no stage asked.
  private bool IsPaid(string key) =>
    StoredWildCards.ContainsKey(key)
    && Stages
      .Take(CurrentCompletedStage + 1)
      .Any(stage =>
        stage.RequireStacks?.Any(ing => ing.StoredKey == key) == true
      );

  private static bool HoldsTool(string pattern, ItemSlot hand) =>
    hand.Itemstack is { } held
    && WildcardUtil.Match(pattern, held.Collectible.Code.ToString());

  private const string HammerPattern = "game:hammer-*";

  private static bool WantsOffHand(
    ExConstructionStage stage,
    CollectibleObject tool
  ) => stage.OffHandTool != null || tool.Tool == EnumTool.Chisel;

  // A null pattern is the chisel's default, any hammer.
  private static bool HoldsOffHand(string? pattern, EntityAgent byEntity) =>
    byEntity.LeftHandItemSlot?.Itemstack is { } held
    && (
      pattern == null
        ? held.Collectible.Tool == EnumTool.Hammer
        : WildcardUtil.Match(pattern, held.Collectible.Code.ToString())
    );

  private CollectibleObject[] ToolCollectibles(string pattern) =>
    ConstructionHints.Tools(api.World, pattern);

  private void RefuseTool(EntityAgent byEntity, string pattern) =>
    Refuse(
      byEntity,
      "missingtool",
      Lang.Get(
        "exlib:ingameerror-construction-missingtool",
        ToolKindName(pattern)
      )
    );

  private void RefuseOffHand(EntityAgent byEntity, string pattern) =>
    Refuse(
      byEntity,
      "missingoffhand",
      Lang.Get(
        "exlib:ingameerror-construction-missingoffhand",
        ToolKindName(pattern)
      )
    );

  private void Refuse(EntityAgent byEntity, string code, string message) {
    if (
      (byEntity as EntityPlayer)?.Player is IClientPlayer
      && api is ICoreClientAPI capi
    )
      capi.TriggerIngameError(this, code, message);
  }

  /// <summary>Names a tool pattern by its kind: the first dash-separated word of the code path,
  /// looked up as construction-toolkind-{kind} in the pattern's domain (exlib for game). Falls back
  /// to the name of the first matching tool, then to the pattern itself.</summary>
  private string ToolKindName(string pattern) =>
    ToolKindName(api.World, pattern);

  internal static string ToolKindName(IWorldAccessor world, string pattern) {
    int colon = pattern.IndexOf(':');
    string domain = colon < 0 ? "game" : pattern[..colon];
    string path = pattern[(colon + 1)..];
    int dash = path.IndexOf('-');
    string kind = dash < 0 ? path : path[..dash];
    string key =
      $"{(domain == "game" ? "exlib" : domain)}:construction-toolkind-{kind}";
    if (Lang.HasTranslation(key))
      return Lang.Get(key);
    CollectibleObject[] tools = ConstructionHints.Tools(world, pattern);
    return tools.Length == 0 ? pattern : ForeignAsk.NameOf(tools[0]);
  }

  // An ingredient not yet resolved has no match type, so its code decides.
  internal static bool IsPattern(ExConstructionIngredient ing) =>
    ing.MatchesByPattern || ing.Code.Path.Contains('*');

  internal static string IngredientName(
    IWorldAccessor world,
    ExConstructionIngredient ing
  ) {
    if (!IsPattern(ing))
      return ForeignAsk.NameOf(ing.ResolvedItemStack);
    if (ing.Name != null && ing.Bound == null)
      return Lang.Get(ing.Name);
    CollectibleObject[] matching = ConstructionHints.Matching(world, ing);
    return matching.Length > 0
      ? ForeignAsk.NameOf(matching[0])
      : ing.Code.ToString();
  }

  internal static string ExactName(
    IWorldAccessor world,
    ExConstructionIngredient ing
  ) {
    CollectibleObject? found =
      ing.Type == EnumItemClass.Block
        ? world.GetBlock(ing.Code)
        : world.GetItem(ing.Code);
    return found == null ? ing.Code.ToString() : ForeignAsk.NameOf(found);
  }

  /// <summary>Appends what the construction has reached and what its next stage wants: the stage
  /// reached of the required stages (the payable ones without an optional last), then each remaining
  /// ingredient with its count (stored wildcards filled), the tool and the off-hand tool. Appends
  /// nothing once every required stage is built, or when there is none. A stage that wants nothing
  /// adds only the first line. The stage definitions are not changed.</summary>
  /// <param name="world">The world that resolves the ingredients and lists the tools.</param>
  /// <param name="dsc">The block info text to append lines to.</param>
  public void AppendStageInfo(IWorldAccessor world, StringBuilder dsc) {
    int wanted = Stages.Length - 1;
    if (wanted > 0 && Stages[wanted].Optional)
      wanted--;
    if (wanted < 1 || CurrentCompletedStage >= wanted)
      return;
    dsc.AppendLine(
      Lang.Get(
        ExlibLang.ConstructionInfoUnfinished,
        CurrentCompletedStage,
        wanted
      )
    );
    AppendNextStage(world, dsc);
  }

  /// <summary>Appends what the next stage wants; nothing when it wants nothing. One must be left.</summary>
  internal void AppendNextStage(IWorldAccessor world, StringBuilder dsc) {
    ExConstructionStage next = Stages[CurrentCompletedStage + 1];
    ExConstructionIngredient[] stacks = next.RequireStacks ?? [];
    ExConstructionIngredient[] keys = ExtraStacks?.Invoke(next) ?? [];
    if (stacks.Length == 0 && keys.Length == 0 && next.Tool == null)
      return;
    dsc.AppendLine(Lang.Get(ExlibLang.ConstructionInfoNext));
    foreach (ExConstructionIngredient required in stacks) {
      ExConstructionIngredient ing = Filled(required);
      // Only a resolved wildcard finds the collectible a bound one is named by.
      if (ing.Bound != null && IsPattern(ing))
        ing.Resolve(world, $"Block info on {codeForErrorLogging}");
      string name = IsPattern(ing)
        ? IngredientName(world, ing)
        : ExactName(world, ing);
      dsc.Indented(ExlibLang.ConstructionInfoStack, ing.Quantity, name);
    }
    foreach (ExConstructionIngredient key in keys)
      dsc.Indented(
        ExlibLang.ConstructionInfoKey,
        key.Quantity,
        IsPattern(key) ? IngredientName(world, key) : ExactName(world, key)
      );
    if (next.Tool != null)
      dsc.Indented(ExlibLang.ConstructionInfoTool, ToolKindName(next.Tool));
    if (OffHandName(api.World, next) is { } offHand)
      dsc.Indented(ExlibLang.ConstructionInfoOffhand, offHand);
  }

  /// <summary>Appends what every stage takes together, one line an item. A variant an earlier stage of the bill
  /// is to choose is named by the first that fits.</summary>
  internal void AppendBill(IWorldAccessor world, StringBuilder dsc) {
    foreach (
      IGrouping<string, ExConstructionIngredient> item in Stages
        .SelectMany(s => s.RequireStacks ?? [])
        .GroupBy(i => $"{i.Type}|{i.Code}")
    ) {
      ExConstructionIngredient ing = item.First().Clone();
      ing.Fill(StoredWildCards);
      ing.Code = ing.Code.CopyWithPath(
        System.Text.RegularExpressions.Regex.Replace(
          ing.Code.Path,
          @"\{[^}]*\}",
          "*"
        )
      );
      dsc.Indented(
        ExlibLang.ConstructionInfoStack,
        item.Sum(i => i.Quantity),
        IsPattern(ing) ? IngredientName(world, ing) : ExactName(world, ing)
      );
    }
  }

  // The off-hand tool a stage wants by kind name: its own, else the hammer of a chisel stage.
  internal static string? OffHandName(
    IWorldAccessor world,
    ExConstructionStage stage
  ) =>
    stage.OffHandTool != null ? ToolKindName(world, stage.OffHandTool)
    : stage.Tool != null
    && ConstructionHints
      .Tools(world, stage.Tool)
      .Any(c => c.Tool == EnumTool.Chisel)
      ? ToolKindName(world, HammerPattern)
    : null;

  /// <summary>The shape elements completed so far, as "elem/*" selectors for the tesselator.</summary>
  public string[] getShapeElements() =>
    ShapeElementsThrough(Stages, CurrentCompletedStage);

  /// <summary>The shape elements of <paramref name="stages"/> 0 to <paramref name="last"/>, as "elem/*" selectors
  /// for the tesselator; a stage's removed elements leave what earlier stages added.</summary>
  /// <param name="stages">The stages of a construction.</param>
  /// <param name="last">The last stage counted, clamped to the stages.</param>
  /// <returns>The selectors in no order; empty for no stages.</returns>
  internal static string[] ShapeElementsThrough(
    ExConstructionStage[] stages,
    int last
  ) {
    var set = new HashSet<string>();
    for (int i = 0; i <= Math.Min(last, stages.Length - 1); i++) {
      var stage = stages[i];
      if (stage.AddElements != null)
        foreach (var e in stage.AddElements)
          set.Add(e + "/*");
      if (stage.RemoveElements != null)
        foreach (var e in stage.RemoveElements)
          set.Remove(e + "/*");
    }
    return new List<string>(set).ToArray();
  }

  /// <summary>The materials of every completed stage, inclusive of the last built, each ingredient
  /// resolved with the stored variants and its stack size scaled by <paramref name="dropRatio"/>
  /// and rounded at random. What a built stage's <see cref="ExConstructionStage.ReturnStacks"/>
  /// gave back is taken off the matching stacks first, so a stack wholly given back is left
  /// out.</summary>
  /// <param name="dropRatio">The fraction of each stack returned, 0..1.</param>
  /// <param name="rnd">The rounding source; required, a null one fails on the first stack.</param>
  /// <returns>The stacks, empty below stage 1. An ingredient that does not resolve is
  /// left out, and so is a wildcard one with no stored variant.</returns>
  /// <exception cref="NullReferenceException"><paramref name="rnd"/> is null and a stack is
  /// returned.</exception>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public ItemStack[] GetDrops(float dropRatio = 1f, Random? rnd = null) =>
    GetDropsLosing(dropRatio, rnd, null);

  // lost: whether a returned stack's resolved code is scaled by dropRatio; null scales every stack,
  // and a stack it rejects is returned at its full size.
  internal ItemStack[] GetDropsLosing(
    float dropRatio,
    Random? rnd,
    System.Func<string, bool>? lost
  ) {
    if (CurrentCompletedStage < 1)
      return Array.Empty<ItemStack>();

    var list = new List<ItemStack>();
    for (int i = 0; i <= CurrentCompletedStage; i++)
      list.AddRange(PaidStacks(i, true));

    for (int i = 1; i <= CurrentCompletedStage; i++)
      foreach (ItemStack given in ResolveReturns(i))
        foreach (ItemStack held in list) {
          int take = Math.Min(held.StackSize, given.StackSize);
          if (take <= 0 || !held.Collectible.Code.Equals(given.Collectible.Code))
            continue;
          held.StackSize -= take;
          given.StackSize -= take;
        }
    list.RemoveAll(stack => stack.StackSize <= 0);

    foreach (ItemStack stack in list)
      if (lost == null || lost(stack.Collectible.Code.ToString()))
        stack.StackSize = GameMath.RoundRandom(
          rnd,
          stack.StackSize * dropRatio
        );
    return list.ToArray();
  }

  // What the stage was paid with, whole; an any-of never stored is its FormerCode. Left out: one with none, an
  // unresolved one, a wildcard never stored, every any-of of a stage built free.
  private IEnumerable<ItemStack> PaidStacks(int stage, bool withSpent) {
    foreach (var ingredient in Stages[stage].RequireStacks ?? []) {
      if (ingredient.Spent && !withSpent)
        continue;
      if (ingredient.IsAnyOf && freeStages.Contains(stage))
        continue;
      var resolved = ingredient.Clone();
      foreach (var wc in StoredWildCards)
        resolved.FillPlaceHolder(wc.Key, wc.Value);
      string? stored =
        resolved.StoredKey == null
          ? null
          : StoredWildCards.GetValueOrDefault(resolved.StoredKey);
      if (resolved.IsAnyOf) {
        stored ??= resolved.FormerCode;
        if (stored == null)
          continue;
        resolved.Code = new AssetLocation(stored);
      } else if (resolved.StoredKey != null) {
        if (stored == null)
          continue;
        resolved.Code.Path = resolved.Code.Path.Replace("*", stored);
      }

      if (
        resolved.Resolve(
          api.World,
          $"Drop stack for construction stage {stage} on {codeForErrorLogging}"
        )
        && resolved.ResolvedItemStack != null
      )
        yield return resolved.ResolvedItemStack.Clone();
    }
  }

  internal bool HotbarPaysNextStage(IPlayer player) {
    if (CurrentCompletedStage >= Stages.Length - 1)
      return false;
    if (CreativeInstant(player.Entity))
      return true;
    ExConstructionStage stage = Stages[CurrentCompletedStage + 1];
    return Bill(stage, ExtraStacks?.Invoke(stage) ?? []) is { } bill
      && ConstructionPayment
        .Allot(
          bill,
          ConstructionPayment.PayingOrder(
            player.InventoryManager.GetHotbarInventory(),
            player.Entity.RightHandItemSlot
          )
        )
        .Short
        is null;
  }

  /// <summary><see cref="HotbarPaysNextStage"/>, with the off-hand tool the stage wants beside the tool
  /// held. Whether the main hand holds the stage's tool is not asked.</summary>
  internal bool HandsPayNextStage(IPlayer player) {
    if (!HotbarPaysNextStage(player))
      return false;
    ExConstructionStage stage = Stages[CurrentCompletedStage + 1];
    return CreativeInstant(player.Entity)
      || stage.Tool == null
      || player.Entity.RightHandItemSlot?.Itemstack is not { } tool
      || !WantsOffHand(stage, tool.Collectible)
      || HoldsOffHand(stage.OffHandTool, player.Entity);
  }

  // The stage's ingredients with the stored wildcards filled; null when one resolves to nothing.
  private List<ExConstructionIngredient>? Bill(
    ExConstructionStage stage,
    ExConstructionIngredient[] extra
  ) {
    List<ExConstructionIngredient> bill =
    [
      .. (stage.RequireStacks ?? []).Concat(extra).Select(Filled),
    ];
    foreach (var ing in bill) {
      if (
        !ing.Resolve(
          api.World,
          $"Require stack for construction stage on {codeForErrorLogging}"
        ) && !ing.MatchesByPattern
      )
        return null;
    }
    return bill;
  }

  private bool TryConsumeIngredients(
    EntityAgent byEntity,
    ItemSlot handslot,
    out List<ItemStack> taken
  ) {
    taken = [];
    var player = (byEntity as EntityPlayer)?.Player;
    if (player == null)
      return false;

    var stage = Stages[CurrentCompletedStage + 1];
    ExConstructionIngredient[] extra = ExtraStacks?.Invoke(stage) ?? [];
    if (stage.RequireStacks == null && extra.Length == 0)
      return true;

    var hotbar = ConstructionPayment.PayingOrder(
      player.InventoryManager.GetHotbarInventory(),
      handslot
    );
    if (Bill(stage, extra) is not { } bill)
      return false;

    var newWildcards = new Dictionary<string, string>();
    bool creativeInstant = CreativeInstant(byEntity);

    ConstructionPayment.Allotment? allotment = null;
    if (!creativeInstant) {
      allotment = ConstructionPayment.Allot(bill, hotbar);
      if (allotment.Short is { } missing) {
        if (player is IClientPlayer && player.Entity.Api is ICoreClientAPI capi)
          capi.TriggerIngameError(
            this,
            "missingstack",
            Lang.Get(
              "ingameerror-missingstack",
              missing.Quantity,
              IngredientName(api.World, bill[missing.Ingredient])
            )
          );
        return false;
      }
      foreach (var wc in allotment.Stored)
        newWildcards[wc.Key] = wc.Value;
    } else if (hotbar.Any(slot => !slot.Empty))
      foreach (var ing in bill) {
        if (ing.StoreWildCard == null)
          continue;
        newWildcards["wood"] = "oak";
        newWildcards["metal"] = "iron";
        if (ing.AllowedVariants is { Length: > 0 })
          newWildcards.TryAdd(ing.StoredKey!, ing.AllowedVariants[0]);
        else if (
          ConstructionHints
            .Matching(api.World, ing)
            .Select(c => c.Variant?[ing.StoreWildCard])
            .FirstOrDefault(v => v != null) is { } first
        )
          newWildcards.TryAdd(ing.StoredKey!, first);
      }

    foreach (var wc in newWildcards)
      if (!creativeInstant || !IsPaid(wc.Key))
        StoredWildCards[wc.Key] = wc.Value;

    int own = stage.RequireStacks?.Length ?? 0;
    PaidExtras.Clear();
    foreach (var (slot, count, ingredient) in allotment?.Takes ?? []) {
      taken.Add(slot.Itemstack);
      ItemStack paid = slot.TakeOut(count);
      if (ingredient >= own)
        PaidExtras.Add(paid);
      slot.MarkDirty();
    }
    return true;
  }

  /// <summary>The sound vanilla plays for a placed thing that names none of its own.</summary>
  internal static readonly AssetLocation DefaultBuildSound = new(
    "game:sounds/player/build"
  );

  /// <summary>The sound a paid stage plays: a tool stage's own <see cref="ExConstructionStage.Sound"/>;
  /// else the first <see cref="PlaceSound"/> among <paramref name="taken"/>, which a tool stage paying
  /// no <see cref="ExConstructionStage.RequireStacks"/> skips; else the held tool's
  /// <see cref="CraftToolDefault.Sound"/>, or <see cref="DefaultBuildSound"/> on a stage naming no tool.</summary>
  /// <param name="stage">The stage paid.</param>
  /// <param name="toolCode">The main-hand item's full code; null for an empty hand.</param>
  /// <param name="taken">The stacks the payment took, in the order taken.</param>
  /// <returns>Null when the stage names a tool whose default has no sound or none matches, and no
  /// material that counts has a place sound.</returns>
  internal static AssetLocation? PaidSound(
    ExConstructionStage stage,
    string? toolCode,
    IEnumerable<ItemStack> taken
  ) {
    if (stage.Tool != null && stage.Sound != null)
      return new AssetLocation(stage.Sound);
    if (stage.Tool == null || stage.RequireStacks is { Length: > 0 })
      foreach (ItemStack stack in taken)
        if (PlaceSound(stack) is { } placed)
          return placed;
    if (stage.Tool == null)
      return DefaultBuildSound;
    return
      CraftSequenceRegistry.Shared.ToolDefault(toolCode)?.Sound is { } sound
      ? new AssetLocation(sound)
      : null;
  }

  /// <summary>The place sound of <paramref name="stack"/>: its block's, else its ground-storable
  /// sound, else the <see cref="CraftPlaceDefault"/> its code matches; null when it has none.</summary>
  internal static AssetLocation? PlaceSound(ItemStack stack) {
    AssetLocation? sound = null;
    if (stack.Block != null)
      sound = stack.Block.Sounds?.Place.Location;
    sound ??= stack
      .Collectible.GetBehavior<CollectibleBehaviorGroundStorable>()
      ?.StorageProps?.PlaceRemoveSound?.Clone()
      .WithPathPrefixOnce("sounds/");
    return sound
      ?? (
        CraftSequenceRegistry
          .Shared.PlaceDefault(stack.Collectible.Code?.ToString())
          ?.Sound
          is { } fallback
          ? new AssetLocation(fallback)
          : null
      );
  }

  /// <summary>Rewrites each stored variant that is a full code <paramref name="code"/> replaces.</summary>
  /// <param name="code">The replacement of a stored code, or null for a value that is not a remapped code.</param>
  /// <returns>How many stored variants changed.</returns>
  internal int RelocateStored(System.Func<string, string?> code) {
    int changed = 0;
    foreach ((string key, string value) in StoredWildCards.ToArray())
      if (code(value) is { } replacement) {
        StoredWildCards[key] = replacement;
        changed++;
      }
    return changed;
  }

  /// <summary>Writes the stored variants and the stage index to the keys the game's construction reads,
  /// the stage's name to <c>currentStageName</c> and the indices of the stages built free in creative to
  /// <c>freeStages</c>. The name is left out for a stage that has none; with no stage table bound it is
  /// the name last read. <c>freeStages</c> is left out when there is none.</summary>
  /// <param name="tree">The tree written into.</param>
  public void ToTreeAttributes(ITreeAttribute tree) {
    var wildcards = new TreeAttribute();
    foreach (var wc in StoredWildCards)
      wildcards[wc.Key] = new StringAttribute(wc.Value);
    tree["wildcards"] = wildcards;
    tree.SetInt("currentStage", CurrentCompletedStage);
    string? name =
      Stages.Length == 0
        ? savedStageName
        : Stages.ElementAtOrDefault(CurrentCompletedStage)?.Name;
    if (name != null)
      tree.SetString("currentStageName", name);
    if (freeStages.Count > 0)
      tree["freeStages"] = new IntArrayAttribute([.. freeStages.Order()]);
    else
      tree.RemoveAttribute("freeStages");
  }

  /// <summary>Reads the stored variants and the stage from the keys the game's construction writes, the
  /// stages built free from <c>freeStages</c>, and the stage's name from <c>currentStageName</c>. With a stage table bound, the stage of that name is
  /// read; with no name, or one no stage has, the index is, one past the last as the last and one below 0
  /// as 0. Before <see cref="LateInit(ExConstructionStage[], ICoreAPI, Func{Vec3d}, string)"/> index and
  /// name are kept as read and resolved there.</summary>
  /// <param name="tree">The saved or synced tree; a missing stage reads as 0.</param>
  public void FromTreeAttributes(ITreeAttribute tree) {
    StoredWildCards.Clear();
    if (tree["wildcards"] is TreeAttribute wildcards)
      foreach (var entry in wildcards)
        if (entry.Value is StringAttribute s)
          StoredWildCards[entry.Key] = s.value;
    freeStages.Clear();
    if (tree["freeStages"] is IntArrayAttribute free)
      freeStages.UnionWith(free.value);
    CurrentCompletedStage = tree.GetInt("currentStage", 0);
    savedStageName = tree.GetString("currentStageName");
    ResolveStage();
  }

  private WorldInteraction[]? hint;
  private ExConstructionStage[]? hintStages;
  private int hintNextStage = -1;
  private int hintOwed = -1;
  private readonly Dictionary<string, string> hintWildCards = new();

  /// <summary>The build-material hover help for the next stage.</summary>
  /// <returns>One interaction per required ingredient listing the stacks that satisfy it, a single
  /// stack-less interaction when the stage requires nothing, or null when construction is
  /// complete, the next stage is <see cref="ExConstructionStage.Optional"/> or an ingredient does not
  /// resolve. The last answer is kept while the stages, the next stage and the stored variants
  /// are unchanged, and the world is scanned once per distinct filled ingredient. The arrays are
  /// shared; callers do not mutate them.</returns>
  public WorldInteraction[]? GetInteractionHelp() {
    int next = CurrentCompletedStage + 1;
    if (next >= Stages.Length || Stages[next].Optional)
      return null;
    int owed = (ExtraStacks?.Invoke(Stages[next]) ?? []).Sum(i => i.Quantity);
    if (
      hintStages == Stages
      && hintNextStage == next
      && hintOwed == owed
      && SameWildCards(hintWildCards, StoredWildCards)
    )
      return hint;

    hint = BuildInteractionHelp(Stages[next]);
    hintStages = Stages;
    hintNextStage = next;
    hintOwed = owed;
    hintWildCards.Clear();
    foreach (var wc in StoredWildCards)
      hintWildCards[wc.Key] = wc.Value;
    return hint;
  }

  private static bool SameWildCards(
    Dictionary<string, string> a,
    Dictionary<string, string> b
  ) {
    if (a.Count != b.Count)
      return false;
    foreach (var wc in b)
      if (!a.TryGetValue(wc.Key, out var value) || value != wc.Value)
        return false;
    return true;
  }

  private WorldInteraction[]? BuildInteractionHelp(ExConstructionStage stage) {
    var list = new List<WorldInteraction>();
    if (stage.Tool != null) {
      ItemStack[] tools = ToolCollectibles(stage.Tool)
        .Select(t => new ItemStack(t))
        .ToArray();
      list.Add(
        new WorldInteraction {
          ActionLangCode = "exlib:rcc-hold-tool",
          Itemstacks = tools,
          GetMatchingStacks = (wi, bs, es) => tools,
          MouseButton = EnumMouseButton.Right,
        }
      );
      ItemStack[] offHand = (
        stage.OffHandTool != null ? ToolCollectibles(stage.OffHandTool)
        : ToolCollectibles(stage.Tool).Any(c => c.Tool == EnumTool.Chisel)
          ? api
            .World.Collectibles.Where(c => c?.Tool == EnumTool.Hammer)
            .ToArray()
        : []
      ).Select(t => new ItemStack(t)).ToArray();
      if (stage.OffHandTool != null || offHand.Length > 0)
        list.Add(
          new WorldInteraction {
            ActionLangCode = "exlib:rcc-offhand-tool",
            Itemstacks = offHand,
            GetMatchingStacks = (wi, bs, es) => offHand,
            MouseButton = EnumMouseButton.Right,
          }
        );
    }
    foreach (var required in stage.RequireStacks ?? []) {
      var ingredient = Filled(required);
      if (
        !ingredient.Resolve(
          api.World,
          $"Interaction help on {codeForErrorLogging}"
        )
      )
        return null;

      var collectibles = ConstructionHints.Matching(api.World, ingredient);
      var matching = new ItemStack[collectibles.Length];
      for (int i = 0; i < matching.Length; i++)
        matching[i] = new ItemStack(collectibles[i], ingredient.Quantity);
      list.Add(
        new WorldInteraction {
          ActionLangCode = stage.ActionLangCode,
          Itemstacks = matching,
          GetMatchingStacks = (wi, bs, es) => matching,
          MouseButton = EnumMouseButton.Right,
        }
      );
    }
    ExConstructionIngredient[] keys = ExtraStacks?.Invoke(stage) ?? [];
    if (keys.Length > 0) {
      var fasteners = new List<ItemStack>();
      foreach (ExConstructionIngredient key in keys)
        if (IsPattern(key))
          fasteners.AddRange(
            ConstructionHints
              .Matching(api.World, key)
              .Select(c => new ItemStack(c, key.Quantity))
          );
        else if (api.World.GetItem(key.Code) is { } item)
          fasteners.Add(new ItemStack(item, key.Quantity));
      ItemStack[] keyStacks = [.. fasteners];
      list.Add(
        new WorldInteraction {
          ActionLangCode = "exlib:rcc-key",
          Itemstacks = keyStacks,
          GetMatchingStacks = (wi, bs, es) => keyStacks,
          MouseButton = EnumMouseButton.Right,
        }
      );
    }
    if (list.Count == 0)
      list.Add(
        new WorldInteraction {
          ActionLangCode = stage.ActionLangCode,
          MouseButton = EnumMouseButton.Right,
        }
      );
    return list.ToArray();
  }
}
