# Supported API

This page is the list of types your mod may build on, and the promise that comes with them. Every public type of `exlib.dll` is on it. A type that is public in the assembly but absent from this page carries `[EditorBrowsable(Never)]`: it is public because the game engine has to see it, not because a mod is meant to call it, and it can change in any release. A test in this repository fails when the assembly and this page disagree in either direction, so the list cannot quietly go stale.

From 1.0.0 on the promise is a deprecation window, not permanence. A public member listed here is never deleted outright: it spends one full release marked `[Obsolete]`, with the attribute naming its replacement, and only then goes. Until 1.0.0 exlib is not stable: a minor release may change or remove a member of this page at once, and the changelog marks each such change **Breaking** and names what to use instead. A patch release never does. Members that are marked for removal now are listed under [Obsolete members](#obsolete-members) at the foot of the page.

The industry layer is the exception. It ships as a second assembly, `exlib.industry.dll`, beside the framework in the same mod folder and as the `ExpandedLib.Industry` package. Its types are public and meant to be reused, but they are the family's content layer rather than the framework: they change without notice, they are listed separately under [Extending Industry](#extending-industry), and the promise above does not cover them.

Read the page by activity. The sections are named for what you are doing - registering classes, persisting state, wiring a network - rather than by namespace, and each row names its type, says in one line what it is for, and links to the page that teaches it. Follow that link when you want to learn the system; the row itself is the answer when all you need to know is whether something is safe to depend on.

## Starting a mod

Two source-generated classes covering exlib's own assets: the framework's lang keys, and its config values. `ExlibValues.AmbientTemperature` is the kind of thing a machine reads from here. Your mod gets the same pair under its own domain's name once you set `<AssetDomain>` - see [Source Generators](Source-Generators).

| Type | What it is for | Page |
| --- | --- | --- |
| `ConstructionTextSource` | Reads every block's construction stage bills into process edges: each named material, summed over the stages, to the block it builds. | [Extending-Processes](Extending-Processes) |
| `CraftSequenceTextSource` | Reads the craft sequences into process edges: a sequenced grid recipe, at its machine, in as many steps as the sequence has. | [Extending-Processes](Extending-Processes) |
| `ExlibLang` | Source-generated typed lang-key class for `assets/exlib/lang/en.json`: one `public const string` member per key. | this page |
| `ExlibValues` | Source-generated static accessor for `ExlibConfig`'s tunables: `ConfigFileName`, `Load(ICoreAPI)` and one read-only property per config value. | this page |

## Registering classes and commands

The game wants every block, item, behaviour, command and preference class handed to it by name, in a list you maintain and can silently fall out of step with. These types replace that list with attributes and one reflection pass. The neighbouring questions that come with registration are here too: registering a recipe type of your own, asking whether another mod is installed before gating content on it, and applying Harmony patches once per process rather than once per load.

| Type | What it is for | Page |
| --- | --- | --- |
| `ExKeyedRegistry<T>` | A process-wide, case-insensitive registry of items keyed by a string code derived from each item. | [Registries](Registries) |
| `IProcessTextSource` | One family of process data read into process edges for the generated Made from and Used for lines. | [Extending-Processes](Extending-Processes) |
| `IProgressReader` | Reads how far a stack part way through a process has come, for the tooltip's Unfinished and Next lines. | [Extending-Processes](Extending-Processes) |
| `ProcessDetail` | One qualifier of a process edge: a lang key with its arguments. | [Extending-Processes](Extending-Processes) |
| `ProcessEdge` | One way a collectible is made from another: input, output, process, station and qualifiers. | [Extending-Processes](Extending-Processes) |
| `ProcessListEntry` | One route of a collectible's handbook list: its translated head, its detail lines and the codes the head names. | [Extending-Processes](Extending-Processes) |
| `ProcessText` | The process text generator: builds the edges from the registered sources once per world and prints the Made from and Used for lines and the progress pair. | [Extending-Processes](Extending-Processes) |
| `ProcessTextInfo` | The collectible behaviour that prints the generated lines at the top of a stack's tooltip. | [Extending-Processes](Extending-Processes) |
| `ProcessWords` | The translation and name lookups the generated lines are printed with. | [Extending-Processes](Extending-Processes) |
| `ProgressState` | How far a part-worked stack has come: output, units done and total, and its next step. | [Extending-Processes](Extending-Processes) |
| `RecipeDiagramTextSource` | Reads the grid recipes keyed to a diagram into process edges, naming the diagram and whether it is kept. | [Extending-Processes](Extending-Processes) |
| `WorkProgress` | The attribute keys a piece taken out of a station part worked carries (step, progress within the step, route, diagram), the same on every station, so a station that takes the piece again resumes from them. | [Extending-Processes](Extending-Processes) |
| `ReflectionScan` | Shared reflection helper for the attribute-driven registries (EntityRegistry, CommandRegistry, PreferenceRegistry). | [Registries](Registries) |
| `ExMods` | The three rungs for reacting to another mod being installed: IsLoaded/AtLeast, WhenLoaded, and a world-config flag a JSON patch condition can gate on. | [Registries](Registries) |
| `ExHarmony` | The Harmony bootstrap every reference mod copied by hand: patch an assembly's uncategorised classes once per process (by mod id or by an explicit string id), apply a category only when a required mod is loaded, and unpatch once the last side that patched lets go. | [Registries](Registries) |
| `ExModSystem` | The zero-line registration rung: a `ModSystem` base whose `Start`/`StartServerSide`/`StartClientSide`/`AssetsFinalize` run the config, entity, command and preference registries for that phase and host the mod's own modules through `ExModuleHost`, then an empty overridable hook. | [Registries](Registries) |
| `ExModuleAttribute` | Declares an assembly as a module - an extension driven through the lifecycle of the mod named in `Host`, with a `Requires` order, a shipping `Mod` id and an opt-in Harmony patch. | [Modules](Modules) |
| `IExModule` | The entry point of a module: driven through the phases of its host's lifecycle, in the order `ExModules.For` gives it among the host's other modules. | [Modules](Modules) |
| `ExModuleInfo` | One discovered module: its id, host, shipping mod, requirements, assembly and entry points. | [Modules](Modules) |
| `ExModuleSet` | One host's modules in dependency order, and the errors that excluded any of them. | [Modules](Modules) |
| `ExWorldState` | When a world starts loading, returns exlib's process-wide registries to their fresh-process state: on the server every time, on a client only when it joins a remote server; `ResetsOnLoad` answers which, and whether that side loads the catalogues at `AssetsFinalize`. | [Lifecycle](Lifecycle) |
| `ExModules` | Finds every module in the process and, per host, keeps only the ones whose shipping mod is enabled and orders the rest by `Requires`. | [Modules](Modules) |
| `ExModuleHost` | One driver instance's modules: owns their entry-point instances and runs them through the same registries and phases as a main assembly. | [Modules](Modules) |
| `BlockBehaviorRegisterAttribute` | Registers a BlockBehavior class. | [Registries](Registries) |
| `BlockEntityBehaviorRegisterAttribute` | Registers a BlockEntityBehavior class. | [Registries](Registries) |
| `BlockEntityRegisterAttribute` | Registers a BlockEntity class. | [Registries](Registries) |
| `BlockRegisterAttribute` | Registers a Block class. | [Registries](Registries) |
| `CollectibleBehaviorRegisterAttribute` | Registers a CollectibleBehavior class. | [Registries](Registries) |
| `CropBehaviorRegisterAttribute` | Registers a CropBehavior class. | [Registries](Registries) |
| `EntityBehaviorRegisterAttribute` | Registers an EntityBehavior class. | [Registries](Registries) |
| `EntityRegisterAttribute` | Registers an Entity class. | [Registries](Registries) |
| `EntityRegistry` | Reflection-driven class registration for mods built on ExpandedLib. | [Registries](Registries) |
| `ExDomainAttribute` | Declares the asset domain an assembly's registered classes and code-first definitions are keyed under, so KeyFor can resolve a key from a Type alone rather than from the domain of whoever is asking. | [Registries](Registries) |
| `ExPublishedSaveKeysAttribute` | Marks an assembly whose bare block-entity keys are in published saves; a bare key it and an unmarked assembly both claim is registered to it. | [Registries](Registries) |
| `ItemRegisterAttribute` | Registers an Item class. | [Registries](Registries) |
| `RegisterAttribute` | Base for the kind-specific registration attributes. | [Registries](Registries) |
| `CommandRegisterAttribute` | Marks an IExCommand class for automatic registration by RegisterAll; the class supplies an Register body and needs no wiring in the mod system. | [Commands](Commands) |
| `CommandRegistry` | Reflection-driven chat-command registration, the command-side counterpart to EntityRegistry. | [Commands](Commands) |
| `IExCommand` | A self-contained chat command. | [Commands](Commands) |
| `IExSubCommand` | A chat sub-command that attaches itself to an existing top-level command rather than creating its own, so one mod can hang options off another's command (e.g. iiex's `measure` under the library's `.exmod` root) without that command declaring them up front. | [Commands](Commands) |
| `RegistrySubCommand<T>` | A `/exmod <name>` sub-command over one keyed registry: no argument lists every code, a code shows that entry, further words are handed to `Set`. Derive once for a new `ExKeyedRegistry`-backed `/exmod` sub-command. | [Commands](Commands) |
| `SubCommandRegisterAttribute` | Marks an IExSubCommand class for automatic registration by RegisterAll, the sub-command counterpart to CommandRegisterAttribute: the registry resolves the ParentName command and lets the class attach itself. | [Commands](Commands) |
| `ExPreferences` | Store for per-player display preferences shared by every Expanded mod (e.g. iiex's metric/imperial unit system). | [Registries](Registries) |
| `IExPreference` | A single per-player, client-side display preference (e.g. the metric/imperial unit system). | [Registries](Registries) |
| `MeasurePreference` | The `IExPreference` that stores a player's metric or imperial display choice, the sample implementation the `.exmod measure` command sets. | [Registries](Registries) |
| `PreferenceRegisterAttribute` | Marks an IExPreference class for automatic registration by RegisterAll, so a mod system needs no hand-written wiring. | [Registries](Registries) |
| `PreferenceRegistry` | Reflection-driven preference registration for mods built on ExpandedLib, the preference-side counterpart to CommandRegistry. | [Registries](Registries) |
| `ExRecipeCosts` | Rewrites the ingredient quantities and grid output count of grid crafting recipes and right-click-construction (RCC) blocks to a named cost profile from a catalogue, giving a mod a balance toggle such as `cheap` against `normal`. | [Recipe-Costs](Recipe-Costs) |
| `ExRecipeRegistry` | Registers a RecipeRegistryGeneric&lt;T&gt; for a mod's own recipe type through ICoreAPI.RegisterRecipeRegistry, plus the server-side asset load into the list it returned. | [Registries](Registries) |
| `ExRecipeProfiles` | Process-wide registry of RecipeProfiles keyed by mod code, for mods that expose recipe-cost levels (`normal`, `cheap`, ...). | [Recipe-Costs](Recipe-Costs) |
| `RecipeCostEntry` | One managed recipe in a mod's cost catalogue: its kind, the wildcard code that locates it, and one self-contained RecipeProfileCost per cost profile (`normal`, `cheap`, ...). | [Recipe-Costs](Recipe-Costs) |
| `RecipeProfile` | A mod's registration with the shared recipe-cost framework: everything ExRecipeProfiles needs to read, fill, persist and apply that mod's cost catalogue, plus get and set the active level the `/exmod recipes <code> <level>` command flips. | [Recipe-Costs](Recipe-Costs) |
| `RecipeProfileCost` | Everything one cost profile (e.g. `cheap`) changes for a single recipe, self-contained: a profile is the complete cost picture of that recipe at that level: ingredient quantities, returned stack counts, output count or RCC stages. | [Recipe-Costs](Recipe-Costs) |

## Configuring a mod

Gameplay numbers a player can edit, without the string keys and unchecked casts of reading a JSON file by hand. You declare a config class; these types load and save it, hold each value to a declared range in both directions, expose it to the generic `/exmod config` command, reset a tunable whose meaning changed in a later release, and carry the server's copy to clients when the server owns the answer.

| Type | What it is for | Page |
| --- | --- | --- |
| `ConfigSyncPacket` | One mod's config section, carried server to client by `ExConfigSyncModSystem`: the host's `ExportJson` output, addressed by mod id so the receiving side can find the matching registered store. | [Config-System](Config-System) |
| `ExConfig` | Loads every generated config accessor in an assembly by reflection (`LoadAll`), so a `ModSystem` never names its own config types. | [Config-System](Config-System) |
| `ExConfigAccessorAttribute` | Stamped by `ExConfigGenerator` on every accessor class it emits, so `ExConfig.LoadAll` can find it. | [Config-System](Config-System) |
| `ExConfigDocument` | A shared, mod-sectioned config file under `ModConfig` (e.g. `ex_values.json` / `ex_recipes.json`): one file whose top-level keys are mod ids, each holding that mod's config object. | [Config-System](Config-System) |
| `ExConfigEditResult` | The result of an attempted config edit, with enough detail for the command to report it. | [Config-System](Config-System) |
| `ExConfigEditStatus` | Outcome category of an Set attempt. | [Config-System](Config-System) |
| `ExConfigMigration` | Declares that upgrading a mod into or past ToVersion resets the named config properties to their coded defaults, discarding the player's saved tuning for those keys only. | [Config-System](Config-System) |
| `ExConfigProfiles` | Process-wide registry of the config stores mods expose to the generic `/exmod config` command, keyed by mod id. | [Config-System](Config-System) |
| `ExConfigRangeAttribute` | Declares the valid numeric range for a config tunable, enforced by ExConfigRegister<T> both when a player edits it live (`/exmod config` rejects an out-of-range value) and on load (a file edited out of range is reset to the coded default). | [Config-System](Config-System) |
| `ExConfigRegister<T>` | Shared loader and saver for a mod's JSON gameplay tunables. | [Config-System](Config-System) |
| `ExConfigRegisterAttribute` | Marks a config POCO implementing `IExVersionedConfig` for which the `ExConfigGenerator` source generator emits a static accessor class. | [Config-System](Config-System) |
| `ExRecipeProfileAttribute` | Added alongside `[ExConfigRegister]` on a recipe-cost catalogue config to have `ExConfigGenerator` also emit that mod's `RecipeProfile` registration. | [Recipe-Costs](Recipe-Costs) |
| `IExConfigAccess` | Non-generic view over a config store (ExConfigRegister<T>) that the `/exmod config` command uses to list, read and set a mod's tunables by name without knowing the concrete config type. | [Config-System](Config-System) |
| `IExVersionedConfig` | A JSON config POCO that records the mod version it was last written under. | [Config-System](Config-System) |

## Defining blocks, items and recipes in code

Blocks, items and recipes described in C# instead of hand-written JSON under `assets/`, so a renamed variant or a mistyped shape path is a compile error rather than a surprise at world load. The builders here produce exactly what the game's object loader reads, and the layout types turn an ASCII diagram of a structure into the tables that loader expects. [Getting Started](Getting-Started) walks one block through from definition to boot.

| Type | What it is for | Page |
| --- | --- | --- |
| `ConstructionRefit` | Typed builder for one entry of the `refits` list, a further set of parts a finished machine takes: its stages, its need and the cells it opens or closes. | [Construction](Construction) |
| `ConstructionStage` | One construction stage: the shape elements it adds/removes, the materials it requires, the materials it gives back and optionally the tool it is worked with. | [Code-First-Definitions](Code-First-Definitions) |
| `ConstructionStages` | Typed builder for the `ExRightClickConstructable` behavior's `stages` table, its lost-on-break list and its `paidTextures` bindings. | [Code-First-Definitions](Code-First-Definitions) |
| `ExBlockDef` | A code-first block definition: a fluent builder producing the JObject the vanilla object loader (`ModRegistryObjectTypeLoader`) consumes for a `blocktypes/` asset. | [Code-First-Definitions](Code-First-Definitions) |
| `ExCodes` | Catalogue of exlib's own block codes that multiblock layouts are drawn from. | [Code-First-Definitions](Code-First-Definitions) |
| `ExDefDomainAttribute` | Overrides the domain a definition provider's `Definitions(string)` factory is handed, so one assembly can emit into several domains instead of only its own mod id. | [Code-First-Definitions](Code-First-Definitions) |
| `ExDefinitions` | Process-wide registry of code-first block definitions. | [Code-First-Definitions](Code-First-Definitions) |
| `ExFitsOneBlock` | Collectible behavior, listed ahead of GroundStorable, that refuses a sneak and right click placement of a stack longer than one block. | [Code-First-Definitions](Code-First-Definitions) |
| `ExIngredients` | Vanilla crafting ingredients shared across the mods' code-first recipe files. | [Code-First-Definitions](Code-First-Definitions) |
| `ExItemDef` | Code-first item definition, the item-side sibling of ExBlockDef. | [Code-First-Definitions](Code-First-Definitions) |
| `ExRecipeDef` | Code-first recipe file, the recipe-side sibling of ExBlockDef and ExItemDef. | [Code-First-Definitions](Code-First-Definitions) |
| `ExReleases` | The releases of each domain and which of them a process ships; a def marked with a later release is withheld from `ExDefinitions.Blocks` and `Items`. | [Code-First-Definitions](Code-First-Definitions) |
| `ExShipsAttribute` | Declares the release an assembly's domain ships and the order of its releases. | [Code-First-Definitions](Code-First-Definitions) |
| `ExReleasePagesAttribute` | Marks handbook descriptors of an assembly's domain as belonging to a release a client of an earlier release drops. | [Code-First-Definitions](Code-First-Definitions) |
| `ExReleaseAssetsAttribute` | Marks asset files of an assembly's domain, such as a vanilla patch, as belonging to a release a process of an earlier release drops before the patch loader reads them. | [Code-First-Definitions](Code-First-Definitions) |
| `ExRolledSheet` | Collectible behavior that draws a sheet item rolled in a vanilla scroll rack, as vanilla's paper is, and as itself everywhere else. | [Code-First-Definitions](Code-First-Definitions) |
| `ExStorage` | The rule that classifies an item for ground storage and shelves and derives its pile, pose, lean and shelf slot from its bounds. | [Code-First-Definitions](Code-First-Definitions) |
| `StorageMeasure` | One item variant's posed extents in voxels, fill and first texture, as `StorageEmitter` measures them from its shape. | [Code-First-Definitions](Code-First-Definitions) |
| `StorageVariant` | What `ExStorage.Store` writes for one variant of an item: GroundStorable properties, an exemption reason, or neither. | [Code-First-Definitions](Code-First-Definitions) |
| `ExVariantGroup` | One variant group of an ExBlockDef, as rendered into the block's code. | [Code-First-Definitions](Code-First-Definitions) |
| `ExVariantRelease` | The codes of one def that belong to a release other than the def's own. | [Code-First-Definitions](Code-First-Definitions) |
| `GridRecipeBuilder` | Fluent builder for one grid (crafting-table) recipe object, the entries of a `recipes/grid/*.json` file. | [Code-First-Definitions](Code-First-Definitions) |
| `GoneStage` | What a row of `ConstructionStages.Gone` writes into the saved tree of a part that stood on a stage no longer in the list: moved keys, paid values and marks. | [Construction](Construction) |
| `IExBlockDefProvider` | Implemented by a block class that authors its own code-first definitions, co-located with the class they configure. | [Code-First-Definitions](Code-First-Definitions) |
| `IExDef` | The common surface of a code-first definition - a block (ExBlockDef), item (ExItemDef) or recipe file (ExRecipeDef): the synthetic-asset AssetLocation the loader keys on, plus the built JSON payload. | [Code-First-Definitions](Code-First-Definitions) |
| `IExDefinitionContributor` | Implemented by a module or main assembly entry point that emits code-first definitions depending on loaded assets; run by ExDefinitions.RunContributors at AssetsLoaded 0.04, right before injection. | [Code-First-Definitions](Code-First-Definitions) |
| `IExBlockDefDecorator` | Implemented by a class that edits every block def of the process in place as it registers, whether a provider's or a contributor's. | [Code-First-Definitions](Code-First-Definitions) |
| `IExItemDefDecorator` | Implemented by a class that edits every item def of the process in place as it registers, whether a provider's, a generated family's or a contributor's. | [Code-First-Definitions](Code-First-Definitions) |
| `IExItemDefProvider` | The item-side sibling of IExBlockDefProvider: implemented by a class that authors its own code-first item definitions, one ExItemDef per `itemtypes/` asset, co-located with the class they configure. | [Code-First-Definitions](Code-First-Definitions) |
| `IExRecipeDefProvider` | The recipe-side sibling of IExBlockDefProvider and IExItemDefProvider: implemented by a class that authors its own code-first recipe files, one ExRecipeDef per `recipes/{category}/` asset. | [Code-First-Definitions](Code-First-Definitions) |
| `IngredientBuilder` | Fluent builder for one recipe ingredient - a slot in a grid recipe, or a barrel or other recipe ingredient: `{ type, code[, name, allowedVariants, quantity, isTool] }`. | [Code-First-Definitions](Code-First-Definitions) |
| `IStoredSize` | Implemented by an item class whose stacks differ in drawn size, so ExFitsOneBlock can measure the held stack. | [Code-First-Definitions](Code-First-Definitions) |
| `KnownRootKeys` | The top-level keys the game's object loader reads for a block or item type, taken by reflection from the loader's target types. | [Code-First-Definitions](Code-First-Definitions) |
| `LayoutCell` | One parsed cell of a structure layout: its offset from the principal and the legend symbol. | [Code-First-Definitions](Code-First-Definitions) |
| `MultiblockBuilder` | Typed builder for a block's `multiblockStructure` attribute: the `blockNumbers` map and the `offsets` table. | [Code-First-Definitions](Code-First-Definitions) |
| `MultiblockLayoutBuilder` | Authors a `multiblockStructure` from ASCII layer diagrams: Legend maps characters to block codes, one Layer per Y level draws the build as a top-down grid (grid rules in StructureLayout). | [Code-First-Definitions](Code-First-Definitions) |
| `StorageClass` | The ground-storage class an item variant falls in. | [Code-First-Definitions](Code-First-Definitions) |
| `StorageFacts` | What ExStorage.Classify reads of one item variant. | [Code-First-Definitions](Code-First-Definitions) |
| `StorageSpec` | The ground-storage layout ExStorage.Classify gives an item variant. | [Code-First-Definitions](Code-First-Definitions) |
| `StructureLayout` | Parses the ASCII layer diagrams the multiblock and filler DSLs are authored with. | [Code-First-Definitions](Code-First-Definitions) |
| `VanillaCodes` | The catalogue of vanilla block codes the mod family's multiblock layouts are drawn from, named once here so that a typo in a Legend is a compile error rather than a `blockNumbers` entry matching no block, which throws nowhere and leaves the structure unable to complete. | [Code-First-Definitions](Code-First-Definitions) |

## Checking content

The guards that catch a dangling block code, a name with no translation, a recipe whose output nothing registers. They already run at load and from `/exmod verify` without you naming them, so the types here are for the other two cases: running the same guards in your own test suite, against a repository tree rather than a live game, and registering a check of your own that runs beside the shipped ones.

| Type | What it is for | Page |
| --- | --- | --- |
| `ICheckSource` | What a check reads: the codes, files and definitions of one or more domains, from the game's assets or from a repository tree. `BlockTypes(domain)` and `ItemTypes(domain)` add the JSON blocktypes and itemtypes a domain ships and yield nothing unless implemented. | [Checks](Checks) |
| `ILoadedGame` | The `ICheckSource` a loaded check reads: every registered block and item, what the recipe registries and exlib's job and process catalogues make, and the collectibles a tag-only ingredient takes. | [Checks](Checks#loaded-checks) |
| `LoadedOutput` | One stack a loaded recipe registry or exlib catalogue makes: the registry, block or item, and the code. | [Checks](Checks#loaded-checks) |
| `AssetCheckSource` | The in-game `ICheckSource` and `ILoadedGame`: codes off the live registries, recipes and lang off `ICoreAPI.Assets` (a recipe only while the game holds it), defs off `ExDefinitions` and the domain's enabled blocktype files, collectibles and recipe outputs off the world. | [Checks](Checks) |
| `CheckResult` | One check's findings for one domain: its name, the domain, the error lines found, the lines an exemption took, and the subjects of a finding about two things. | [Checks](Checks) |
| `ExlibChecks` | Runs every content check against one `ICheckSource` (or the live game), the loaded checks against an `ILoadedGame`, and logs the results; `Exempt` takes a finding a mod ships knowingly out of the errors, `Produces` declares a code a mod's machine makes, `Gathered` a code a player takes from the world with no recipe, `CraftingGrid` a crafting grid larger than the hand's that a station offers, and `Runs` names the block that runs a process catalogue. | [Checks](Checks) |
| `ExCheckRegisterAttribute` | Marks a class exposing `static CheckResult Run(ICheckSource, string)` for automatic registration by `ExCheckRegistry.RegisterAll`, so a mod's own content check runs alongside the twelve shipped ones. | [Checks](Checks) |
| `ExCheckRegistry` | Reflection-driven registration for a mod's own content checks, the checks-side counterpart to `EntityRegistry`. | [Checks](Checks) |
| `DefinitionCatalogueCheck` | Checks that every code-first block definition actually produced a registered block. | [Checks](Checks) |
| `LateDefinitionCheck` | Checks that every registered block, item or recipe definition made the injection deadline. | [Checks](Checks) |
| `MultiblockCodesCheck` | Checks that every `multiblockStructure` layout cell names a block some mod registers. | [Checks](Checks) |
| `RecipeCodesCheck` | Checks that every recipe's block output names a block the mod registers. | [Checks](Checks) |
| `LangCoverageCheck` | Checks that every block code resolves to a name in every locale shipped. | [Checks](Checks) |
| `NetworkNodeContractCheck` | Checks the structural rules a network-node definition and a declared membership must obey. | [Checks](Checks) |
| `PinnedNetworkNodesCheck` | Checks that no shipped layout pins the orientation of a network node. | [Checks](Checks) |
| `CodePrefixCollisionCheck` | Checks that no block's base code is a proper prefix of another's at a `-` boundary. | [Checks](Checks) |
| `StageWildcardsCheck` | Checks that every construction stage's wildcard ingredient stores a key its refund can resolve. | [Checks](Checks) |
| `GridRecipeShapeCheck` | Checks that every grid recipe's ingredient keys and pattern letters match and its grid is at most the largest crafting grid its domain declares, 3x3 when none. | [Checks](Checks#declaring-a-crafting-grid) |
| `GridRecipeCollisionCheck` | Checks that no two grid recipes of the covered domains match the same input. | [Checks](Checks) |
| `GridOutputVariantCheck` | Checks that a grid recipe crafting an oriented block names its creative default orientation. | [Checks](Checks) |
| `ObtainabilityCheck` | Loaded: checks that every recipe ingredient, job input, construction stage ingredient and creative-listed block of a domain is made by something in the loaded game, one step deep. | [Checks](Checks#loaded-checks) |
| `GatheredSources` | The vanilla codes a player takes from the world with no recipe, each with its item class and how it is taken; `ObtainabilityCheck` counts them as made and a craft walk starts from them. | [Checks](Checks#loaded-checks) |
| `GatheredSources.Source` | One gathered pattern: the item class, the domain-qualified code pattern and how the player takes it. | [Checks](Checks#loaded-checks) |
| `VanillaGridCollisionCheck` | Loaded: checks that no grid recipe of a domain matches the same input as a vanilla one. | [Checks](Checks#loaded-checks) |
| `GameReferencesCheck` | Loaded: checks that every `game:` code a domain's recipes, stages and definitions name is a block or item the game loaded. | [Checks](Checks#loaded-checks) |
| `LoadedStageWildcardsCheck` | Loaded: checks a stored construction wildcard of another domain, such as `game:plank-*`, against the loaded variant groups. | [Checks](Checks#loaded-checks) |
| `CollectibleCollectionsCheck` | Loaded: checks that no collectible of a domain carries a null collection vanilla dereferences. | [Checks](Checks#loaded-checks) |

## Writing a block entity and persisting its state

A block entity is the object the game attaches to one placed block, ticks, and saves with the chunk around it. Keeping a field across a reload normally means writing it into a tree attribute and reading it back, with the key spelled once in each direction and no complaint when you get one half wrong. The bases and the `[Persist]` attribute here do it from the declaration alone. The construction types in the same section cover a block the player raises in stages from materials, which has state of its own to keep.

| Type | What it is for | Page |
| --- | --- | --- |
| `ExBlockEntity` | Block entity base that persists whatever it declares. | [Block-Entities](Block-Entities) |
| `ExBlockEntityBehavior` | Block-entity behaviour base that persists whatever it declares - the `ExBlockEntity` convenience for a block entity whose base slot is already spent. | [Block-Entities](Block-Entities) |
| `BlockEntityCell` | `IsOverAir` on a block entity: true for a client-side entity standing in a cell the client has broken, which must register no renderer, animator, sound or tick listener. | [Block-Entities](Block-Entities) |
| `ExBlockEntityContainer` | Block entity base that persists whatever it declares, on top of vanilla's own inventory - the `ExBlockEntity` convenience for a block entity based on `BlockEntityContainer`. | [Block-Entities](Block-Entities) |
| `ExBlockState` | A block entity's persisted fields, declared once and read and written from that one declaration. | [Block-Entities](Block-Entities) |
| `InfoLines` | The block info lines a blocktype declares it may print, as its `infoLines` attribute; a shared writer asks it before it appends a line. | [Block-Entities](Block-Entities) |
| `PersistAttribute` | Marks a field or auto-property of a block entity as saved state, with no `DeclareState` entry needed. | [Block-Entities](Block-Entities) |
| `IPersistable` | A value that writes itself into a sub-tree; a `[Persist]` member of this type is stored under its key as a nested tree. | [Block-Entities](Block-Entities) |
| `PersistScan` | Finds every `[Persist]` member of a block entity's type by reflection and declares it into an `ExBlockState`. | [Block-Entities](Block-Entities) |
| `SavedOffset` | Positions saved in a tree as offsets from the block entity that saves them. | [Block-Entities](Block-Entities) |
| `BlockBehaviorExOrientable` | Places a block wearing the `side` variant the player's look implies; the family's replacement for vanilla's `HorizontalOrientable`. | this page |
| `BlockBehaviorExOmniRotatable` | Vanilla's slab behaviour `OmniRotatable`, registered as `ExOmniRotatable`, for a block whose code has a dash: the same properties, place modes, rotation and flips, each code built from the whole code. | this page |
| `FootprintClaims` | Lays or frees filler cells of a part that stands already, all of them or none. | [Multiblock-Structures](Multiblock-Structures#cells-taken-after-placing) |
| `IClaimedCells` | On a block entity: the cells it holds beyond its block's declared footprint. | [Multiblock-Structures](Multiblock-Structures#cells-taken-after-placing) |
| `BlockBehaviorExSideChoice` | Declares the two hands of a two-handed block, registered as `ExSideChoice`, told apart by a variant group or, without a `key`, by the first part of the code; `IsMirrored` names the mirrored one; drop and pick give the drawn hand, as does an unturned placement unless the site takes the mirrored hand alone. | [Multiblock-Structures](Multiblock-Structures#a-two-handed-block) |
| `BlockExStairs` | Vanilla's `BlockStairs`, registered as `ExStairs`, for a block whose code has a dash: the same placement, drop, pick, rotation and flips, each code built from the whole code. | this page |
| `ConstructedAnimator` | Owns the animator and ExRightClickConstructable lifecycle shared by constructed, animator-rendered mega-blocks (boiler, engine, converter vessel); its cache key defaults to `AnimatorKeys.Of`, and with a `ClipActions` behaviour on the entity it `Claim`s the build and leaves the posing to the behaviour; `JointElements` names elements (and their children) that get an animator joint although no clip keys them; `WarmStages(stagesPerTick)` tesselates every construction stage's mesh into that cache over ticks, from a client entity's `Initialize`, so a stage click builds none. | [Construction](Construction) |
| `ExConstructionIngredient` | A required material for a construction stage; `StoreWildCard` records the variant paid so later stages and the drops resolve to it. | [Construction](Construction) |
| `ExConstructionStage` | One construction stage: shape elements it adds/removes, the materials it needs and gives back, and optionally the main-hand and off-hand tool it is paid with, in one click. | [Construction](Construction) |
| `ExRccSettings` | Player-tunable settings for the right-click construction system, supplied by each mod from its own config: the salvage ratio and the list of codes lost on a break. | [Construction](Construction) |
| `ExRefit` | A further set of parts a finished machine takes, paid stage by stage: one entry of the `refits` list beside the `stages` of an `ExRightClickConstructable`. | [Construction](Construction) |
| `ExRefitState` | How far a refit of a machine has come: none, marked, begun or complete. | [Construction](Construction) |
| `ExRightClickConstructable` | exlib-owned right-click construction behavior referenced by the mega-blocks (engines, boilers) under the JSON behavior name `ExRightClickConstructable`; `StageCount` is the stages after placing, so a finished part reads `CurrentCompletedStage` equal to it; `PaidTextureSource` gives the texture source with the paid faces and its cache-key suffix for an entity that draws the shape. | [Construction](Construction) |
| `ExRightClickConstruction` | The per-block construction state and logic behind `ExRightClickConstructable`: the stage built, the variants stored, the stage payment, the drops and the hover help. | [Construction](Construction) |
| `IRefitHost` | A block entity whose machine says when a refit may be worked on. | [Construction](Construction) |
| `IFinishedLook` | Implemented by a block, with construction stages or without, whose standing look is only some elements of its shape: `FinishedElements` names the elements the see-through preview of the held block draws. | [Construction](Construction) |
| `IUndrawnElements` | Implemented by a block whose shape holds elements the standing part does not draw: `Undrawn` names the ones never drawn, such as half of a keyed shaft lip, for `BEBehaviorMotion` and the see-through preview; `UndrawnAtRest` the ones only the preview leaves out, such as a cutter fitted later. | [Construction](Construction) |
| `IRestPose` | Implemented by a block whose moving parts rest elsewhere than its shape draws them: `RestClips` the clips the idle machine holds at their last frame, `RestValue` the layout's named values; the see-through preview poses the parts by them. | [Construction](Construction) |
| `CraftPlaceDefault` | The sound a construction stage plays for a paid material that has no place sound of its own. | [Construction](Construction) |

## Renaming and healing blocks

Renaming or removing a block breaks every save that holds it: the world comes back with a hole where the old code was, or with an item stack nothing can resolve. Declare the old-to-new mapping with these types and the migrator rewrites the world on load. The healer covers the other half, a block whose block entity was lost to a failed deserialization or a desync and which is left inert, often unbreakable and impossible to build over.

| Type | What it is for | Page |
| --- | --- | --- |
| `BlockMigrationModSystem` | Server-side world migrator for renamed or re-variantted blocks and items, and a purger for codes a mod drops. | [Migrations-and-Healing](Migrations-and-Healing) |
| `BlockMigrationModSystem.DeclaredRemap` | One declared `(oldCode, newCode)` block remap, before resolution against the world. | [Migrations-and-Healing](Migrations-and-Healing) |
| `CodeRelocation` | Builds remaps for a block that kept its shape but changed identity - a domain move, a rename or both - pairing an explicitly named historical base code with a live one and carrying every variant suffix across unchanged. | [Migrations-and-Healing](Migrations-and-Healing) |
| `IBlockCodeMigration` | Declares how block codes from an older version of a mod are rewritten to their current equivalents, for a renamed or re-varianted block. | [Migrations-and-Healing](Migrations-and-Healing) |
| `IBlockEntityMigration` | Optional companion to IBlockCodeMigration, implemented on the same class when the block carries block-entity state that must survive the swap (inventory, progress). | [Migrations-and-Healing](Migrations-and-Healing) |
| `IBlockRemoval` | Declares block codes purged from the world: deleted where they sit, and stripped from any container or player inventory holding them as an item stack. | [Migrations-and-Healing](Migrations-and-Healing) |
| `IBlockToItemMigration` | Declares blocks of an older version of a mod whose held stacks become items, a stated number of items for each block. | [Migrations-and-Healing](Migrations-and-Healing) |
| `IItemCodeMigration` | The item counterpart of IBlockCodeMigration: declares how item codes from an older version of a mod are rewritten to their current equivalents, for an item that was renamed or moved domain. | [Migrations-and-Healing](Migrations-and-Healing) |
| `ISavedKeyMoves` | Declares the block-entity tree keys a mod has moved or dropped since a release, for the release check; it changes nothing in a save. | [Migrations-and-Healing](Migrations-and-Healing) |
| `SavedKeyMove` | One moved or dropped tree key: its owner class key or `*`, the old name, and the new name or null. | [Migrations-and-Healing](Migrations-and-Healing) |
| `BlockEntityHealModSystem` | Server-side self-healer for orphaned block entities: a block still placed in the world whose BlockEntity was lost to a throwing deserialization or a desync, leaving it inert - no interaction, often unbreakable, impossible to build over. | [Migrations-and-Healing](Migrations-and-Healing) |

## Building a structure

A machine larger than one block needs its cells checked before it may run, an outline the player can see while building it, and collision on every cell rather than only the one holding the block entity. These types carry the layout, authored as ASCII diagrams rather than offset tables, the completion monitoring behind it, and the invisible filler blocks that reserve the rest of the footprint and can host a behaviour such as a power port.

| Type | What it is for | Page |
| --- | --- | --- |
| `BlockBehaviorMultiblockStructure` | Centralises the multiblock build-outline projection: a right click with sneak and sprint held toggles the hologram of missing or incorrect blocks (routed to Interact) and contributes the help line. | [Multiblock-Structures](Multiblock-Structures) |
| `BEBehaviorMultiblockLayout` | The layout check of a multiblock structure (monitor tick, `structureComplete`, build outline, missing-block report) as a block entity behaviour; `BlockEntityMultiblockStructure` adds it itself. | [Multiblock-Structures](Multiblock-Structures) |
| `BlockEntityMultiblock` | Concrete BlockEntityMultiblockStructure for a JSON-only mega-block: orientation, completion monitoring and the incomplete/complete messages with no C# subclass. | [Multiblock-Structures](Multiblock-Structures) |
| `BlockEntityMultiblockMachine` | A multiblock that also runs a production process: the hand-built pattern of BlockEntityMultiblockStructure plus a server-side tick, gated by the readiness that form publishes and started and stopped by its monitor tick. | [Multiblock-Structures](Multiblock-Structures) |
| `BlockEntityMultiblockStructure` | Base block entity for the mod's multiblock machines (blast furnace, cupola, smoke stack). | [Multiblock-Structures](Multiblock-Structures) |
| `BlockEntityMultiblockStructure.MissingCell` | One unsatisfied footprint cell: what stands there, the wanted code, and the outward face it must open to when the mismatch is only orientation; `Unfinished` is set when the wanted block stands but its `ExRightClickConstructable` has stages left, and `Reason`, when set, is its line in the report. | [Multiblock-Structures](Multiblock-Structures) |
| `IStructureFittings` | A block entity whose structure carries fittings on its laid blocks that are no stage of any part; a setup's `complete` calls `FitRemaining()` once the layout stands and every part has its last stage. | [Multiblock-Structures](Multiblock-Structures) |
| `StructureStanding` | How far a block with an `ExRightClickConstructable` stands built: built or not, the stage index, whether a named stage is paid, and a `StructureState`. | [Construction](Construction) |
| `StructureState` | Unbuilt, Building, Built, or Incomplete for a finished multiblock structure whose parts are missing. | [Construction](Construction) |
| `BlockControl` | One row of a block's `attributes.controls` table: the control's id, kind, the alsoIds a click on it may also act as, and the construction stage that builds its part. | [Multiblock-Structures](Multiblock-Structures) |
| `BlockControls` | Reads a block's control table, from its layout or `attributes.controls`, once per block. | [Multiblock-Structures](Multiblock-Structures) |
| `BlockLayouts` | A block's cells, boxes, controls and stage elements, from the layout its `attributes.layout` names or from its attributes without one. | [Multiblock-Structures](Multiblock-Structures) |
| `BlockEntityStructureFiller` | Block entity for an invisible structure-filler block; `PrincipalEntityAt<T>` finds the entity at a cell, looking through a filler to its principal. | [Multiblock-Structures](Multiblock-Structures) |
| `BlockFilledMegastructure` | Shared base for a mega-block that occupies one grid cell but renders across a multi-cell footprint reserved with invisible BlockStructureFiller cells (real per-cell collision, with interaction/break/info rerouted to the principal). | [Multiblock-Structures](Multiblock-Structures) |
| `BlockBehaviorMegablock` | Registered `ExMegablock`: makes an `IFillerHost` block of any base a megablock, with the room and entity checks, the filler cells and the preview. | [Multiblock-Structures](Multiblock-Structures) |
| `BlockBreak` | Whether a break a block behaviour may refuse took the block: `Stands` after `base.OnBlockBroken`, `StandsBlast` after `base.OnBlockExploded`, `Refused` for a break that never calls it. | [Multiblock-Structures](Multiblock-Structures) |
| `BlockStructureFiller` | Invisible, solid placeholder that fills the grid cells a mega-block visually occupies (see StructureFillers). | [Multiblock-Structures](Multiblock-Structures) |
| `CellBoxes` | The boxes of one cell as data: collision, selection, the controls on it and its doors, read from a `fillerOffsets` row or a `principalCell` attribute and turned into the placed orientation. | [Multiblock-Structures](Multiblock-Structures) |
| `CellGrid` | Turns rows of symbols into a cell list: one instance draws one plane (a floor level, an X slice or a Z face), and every layout DSL (multiblock, filler, the testing harness's scene diagrams) is a derivation over it. | [Multiblock-Structures](Multiblock-Structures) |
| `CellReach` | A piece one cell serves over a free cell: the offset to the reached cell and its boxes in that cell's units, read from a `reach` entry. | [Multiblock-Structures](Multiblock-Structures) |
| `CellRole` | What a multiblock layout cell is for, as opposed to what block may occupy it: the layout records the code per cell, a role records the purpose, so a machine can ask its own drawing where its tuyeres are. | [Multiblock-Structures](Multiblock-Structures) |
| `CellRoles` | Facts about CellRole that both the layout builder and its consumers read. | [Multiblock-Structures](Multiblock-Structures) |
| `CollectibleBehaviorMegablockPreview` | Client aiming preview of a megablock block item, registered ExMegablockPreview and attached by `BlockFilledMegastructure` and by a `BlockNetworkNode` that implements `IMegablockFootprint`: tints the footprint the placement would reserve green where clear and red where the room check refuses; `Footprint` returns the two cell sets. | [Multiblock-Structures](Multiblock-Structures) |
| `ControlBox` | A control placed in one cell: its id and its selection box. | [Multiblock-Structures](Multiblock-Structures) |
| `StageSpan` | The build stages at which a box stands: from `From` up to, not including, `Until`, as a construction's completed stage. `Always` is every stage and `Holds(stage)` asks one. | [Multiblock-Structures](Multiblock-Structures) |
| `ClickAnswer` | What a click handler answers: passed on, taken, or refused with an error code and its arguments. | [Multiblock-Structures](Multiblock-Structures) |
| `BlockLock` | Whether the padlock of `Lockable` keeps a player off a block that answers a click itself; a refused client shows the game's line. `TakingRefusal` names what keeps a player from dismantling work on a block, another player's reinforcement included. `HoldsProtection` tells whether the player holds the plumb and square or a padlock. | [Multiblock-Structures](Multiblock-Structures) |
| `ClickPipeline` | Answers the start of every right-click on a machine in one fixed order: projection, padlock, refit diagram, held plumb and square or padlock, before rules, construction, controls, rules, block behaviors. | [Multiblock-Structures](Multiblock-Structures) |
| `ControlBoxes` | Composes a cell's collision and selection boxes from its `CellBoxes` and the states of its controls (door leaves, then control boxes, then body, then the boxes of moving parts at the principal's pose, clipped to the cell), reads the combined state of a control from a principal, and answers a principal's own cell from its `principalCell` through `Collision` and `Selection` (1.22 only). | [Multiblock-Structures](Multiblock-Structures) |
| `ControlHold` | Keeps a held click on a moving control on that control while its box moves: `Latched` names the control the hold is on, `Keeps` says whether a step stays on it, `Relatch` refuses the game's cancel of a hold whose aim only crossed into another cell of the same machine. 1.22 only; before it a hold stands and no cancel is refused. | [Multiblock-Structures](Multiblock-Structures) |
| `ControlOutline` | Draws the hit control's selection outline whole: every box of its id across the controller and its linked fillers, or the one box hit for a body or part hit, in vanilla's width and colour; a block without a `controls` table is outlined as vanilla outlines it. 1.22 only. | [Multiblock-Structures](Multiblock-Structures) |
| `ControlHit` | The control a click or look landed on, read from the selection's box id: `Of` for a forwarded selection, `LookedAt` for the player's look; the id and its alsoIds in the order they are tried, empty for a body hit or a Hidden control. Ids exist on 1.22 only, so every hit before it is a body hit. | [Multiblock-Structures](Multiblock-Structures) |
| `ControlRouter` | Sends a click on a principal to the handler of the control it hit, chosen by id and held item, with one handler for the body's machine-wide verbs. | [Multiblock-Structures](Multiblock-Structures) |
| `ControlState` | What a control or door shows right now: Shown, Open or Hidden. | [Multiblock-Structures](Multiblock-Structures) |
| `DoorLeaf` | The shut and open leaf boxes of one door in one cell, and whether the open leaves still collide. | [Multiblock-Structures](Multiblock-Structures) |
| `DuplicatePolicy` | What SymbolLegend does when a symbol is mapped twice: Throw for a code-first layout, Replace for a filler footprint or a test scene. | [Multiblock-Structures](Multiblock-Structures) |
| `FillerBehavior` | A single behaviour declared on a `fillerOffsets` cell: the registered class Code (e.g. `exlib.BEBehaviorMPFillerPort`), an optional north-orientation ConnectorFace (rotated into the placed orientation by FootprintCells) and optional Properties passed through to the behaviour. | [Multiblock-Structures](Multiblock-Structures) |
| `FillerBehaviorSpec` | One behaviour hosted by a footprint filler cell: a block-entity behaviour code plus, optionally, the block face it exposes a connector on and a Properties config blob. | [Multiblock-Structures](Multiblock-Structures) |
| `FillerCell` | A resolved world-space filler cell carrying its per-cell attachment flag and, when the cell is only partially filled, its collision/selection boxes already rotated into the placed orientation. | [Multiblock-Structures](Multiblock-Structures) |
| `FillerCellSpec` | One north-orientation footprint cell for a mega-block, authored in C#: the offset from the principal, whether other blocks may attach to the filler placed there, any per-cell hosted FillerBehaviorSpec behaviours (MP/pipe ports), and the cell's boxes: CollisionBoxes (null the full cube, empty none), SelectionBoxes, Controls (ControlBox) and Doors (DoorLeaf), set by offset through WithBoxes. | [Multiblock-Structures](Multiblock-Structures) |
| `FillerFaces` | Whether a face of a grid cell is solid: for a structure filler, only where the cell's collision boxes cover the whole face; for any other block, its SideSolid. Also whether a network or mechanical power connector stands on a face. | [Multiblock-Structures](Multiblock-Structures) |
| `FillerLayoutBuilder` | Authors a mega-block `fillerOffsets` footprint from ASCII diagrams (grid rules in Layout and StructureLayout). | [Multiblock-Structures](Multiblock-Structures) |
| `FillerOffset` | A single structure-local filler cell as declared in the `fillerOffsets` JSON array: the offset from the principal (north orientation), whether other blocks may attach to the filler placed there, and an optional set of per-cell collision/selection boxes (north orientation) for footprint cells the mega-block only partially fills, such as a slab. | [Multiblock-Structures](Multiblock-Structures) |
| `FreeCellReach` | Index from a free cell to the structure cells reaching into it, filled when a principal or filler initialises and read by the ray and collision walks through `OwnersOf`. | [Multiblock-Structures](Multiblock-Structures) |
| `GridOptions` | How a CellGrid reads its text: whether a space advances the column, which glyph means empty, an optional anchor glyph, and whether blank rows at the ends of a level count. | [Multiblock-Structures](Multiblock-Structures) |
| `GridPlane` | Which plane a CellGrid draws: rows and columns map to two world axes, the depth argument to the third. | [Multiblock-Structures](Multiblock-Structures) |
| `ICellCollision` | Implemented by a principal's block entity to answer the collision of its cells from the entity's state (`CollisionAt`, null to keep the row's boxes). | [Multiblock-Structures](Multiblock-Structures) |
| `ICellSelection` | Implemented by a principal's block entity to answer the selection of the cells it claims with boxes of their own (`SelectionAt`, null to keep the one box over them). | [Multiblock-Structures](Multiblock-Structures) |
| `IClickPipelineHost` | A block whose right-clicks, on its own cell and on its footprint, are answered by one `ClickPipeline`. | [Multiblock-Structures](Multiblock-Structures) |
| `IControlStates` | Implemented by a principal's block entity or one of its behaviours to answer `StateOf(controlId)` for the controls it owns; null for an id it does not own. | [Multiblock-Structures](Multiblock-Structures) |
| `IMotionSource` | Implemented by a principal's block entity or one of its behaviours to answer `Motion` and `PreviousMotion`, the clips and offsets now and one server tick before, and `MotionValue` for the named numbers of a layout's moving parts. | [Multiblock-Structures](Multiblock-Structures) |
| `IMotionValues` | Implemented by a block to list the names its layout's moving parts follow. | [Multiblock-Structures](Multiblock-Structures) |
| `Protection` | Whether a player may use, or build and take away, at one cell or several, asked of land claims, padlocks and reinforcement together. `Refuses` also tells the player why. | [Multiblock-Structures](Multiblock-Structures) |
| `ProtectionReason` | What refused: a land claim, a padlock or another player's reinforcement. | [Multiblock-Structures](Multiblock-Structures) |
| `ProtectionRefusal` | The first refusal `Protection` finds: the protected cell, the act and the reason. `Tell` shows the player its line. | [Multiblock-Structures](Multiblock-Structures) |
| `LandClaims` | Whether cells lie in a land claim of another owner than the cell an act comes from, for what happens with no player at hand. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `LayoutMotionSource` | Where a moving part of a layout takes its pose from: clip, value, spin or attachment. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutMovingPart` | One part of a layout's `moving` section: its element, source and boxes. | [Multiblock-Structures](Multiblock-Structures) |
| `IControlBoxSource` | Implemented by a principal's block entity or one of its behaviours to answer `ControlBoxesOf(controlId)`, the extra selection boxes of a control in voxels of the north frame; empty for an id it adds none to. | [Multiblock-Structures](Multiblock-Structures) |
| `IFillerHost` | A mega-block whose footprint cells are declared by its `fillerOffsets` attribute node. | [Multiblock-Structures](Multiblock-Structures) |
| `IFillerHostedBehavior` | A behaviour a mega-block can host on one of its footprint cells (see StructureFillers). | [Multiblock-Structures](Multiblock-Structures) |
| `IFillerInteractionTarget` | Optional contract for a principal (controller) block whose interactions depend on which cell of its mega-block footprint was clicked, not merely that some footprint cell was clicked. | [Multiblock-Structures](Multiblock-Structures) |
| `IFillerNeighbourTarget` | Optional contract for a principal (controller) block that reacts, on the server, when a block next to one of its filler cells changes. | [Multiblock-Structures](Multiblock-Structures) |
| `IMultiblockComponent` | A functional component of a multiblock machine (a molten tap, a charging hopper, a tuyere) whose own block entity is not the anchor but belongs to one. | [Multiblock-Structures](Multiblock-Structures) |
| `JsonMultiblockLayout` | Resolves a block's `multiblockLayout` ASCII grid into the same `multiblockStructure`/`fillerOffsets` a code-first definition would have emitted. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutAsset` | A layout file checked against its block: the cells it occupies with their boxes by stage and state, controls, doors, reaches into free cells and the elements each construction stage draws; `ToCellBoxes` gives the `CellBoxes` that `fillerOffsets` rows give. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutAssetCell` | One cell of a layout: its boxes, controls, doors and reaches, and the `pinned` and `emptied` marks. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutBox` | One box of a layout cell in cell units, with the stage names it stands between and its `pinned` mark. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutCellControl` | A control id and its selection box in one layout cell. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutContext` | What a layout is checked against: the cells the block's definition gives a behaviour, port or attach flag, and its stage names. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutControl` | A control a layout places. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutDoor` | The shut, open and opening leaves of one door in a layout cell. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutException` | The failure of a layout's load check, naming the file and the JSON path of the field. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutLoader` | Parses a layout file and checks it against its `LayoutContext`; `Locate` maps a reference to its asset. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutReach` | The pieces a layout cell carries over a free cell, at an offset from it. | [Multiblock-Structures](Multiblock-Structures) |
| `LayoutStage` | A construction stage of a layout and the shape elements it draws. | [Multiblock-Structures](Multiblock-Structures) |
| `MultiblockAnchorLink<T>` | A throttled resolver a functional component (a molten tap, a charging hopper, a tuyere) keeps to find and keep reading the multiblock anchor it belongs to. | [Multiblock-Structures](Multiblock-Structures) |
| `MultiblockCellRoles` | Reads the `multiblockRoles` attribute a code-first layout emits: CellRole to the authored (north-frame) offsets of the cells carrying that role. | [Multiblock-Structures](Multiblock-Structures) |
| `MultiblockConnectors` | Reads the `multiblockConnectors` attribute a code-first layout emits: for each authored (north-frame) offset, the outward faces that cell's occupant must expose a network connector on. | [Multiblock-Structures](Multiblock-Structures) |
| `MultiblockFacings` | Rotates the facing of a multiblock layout's oriented parts, so a structure can require a slab, stairs or door to be placed the right way round rather than merely be present. | [Multiblock-Structures](Multiblock-Structures) |
| `NoSnowCells` | World cells weather snow never forms on, filled by a structure from its `CellRoles.NoSnow` cells or through Mark and Unmark keyed by an owner's position, and saved with the world. | [Multiblock-Structures](Multiblock-Structures) |
| `ReachBox` | A composed box one cell serves over a free cell: it lies in the reached cell, outside 0..1 in the serving cell's units, and carries the offset and control id (1.22 only). | [Multiblock-Structures](Multiblock-Structures) |
| `StructureClick` | One right-click on a machine as its handlers get it: world, player, selection, clicked cell, control id, held stack, sneak and sprint. | [Multiblock-Structures](Multiblock-Structures) |
| `StructureFillers` | Helpers for the invisible mega-block footprint system. | [Multiblock-Structures](Multiblock-Structures) |
| `FillerFaces` | Whether a face of a grid cell is solid for blocks that attach to or rest against it, answered from the collision boxes the cell has, and whether something passes through the face. | [Multiblock-Structures](Multiblock-Structures) |
| `IFillerLightSource` | Optional contract for a principal block whose filler cells give light, such as a furnace whose fire shows at the cells the fire fills. | [Multiblock-Structures](Multiblock-Structures) |
| `IMegablockFootprint` | A block that reserves filler cells around its principal cell and shows that footprint while its item is held. | [Multiblock-Structures](Multiblock-Structures) |
| `IMegablockPlacement` | For a megablock that turns itself on placing or refuses some sites: the variant it puts down and its `SiteRefusal`. | [Multiblock-Structures](Multiblock-Structures) |
| `MegablockFootprint` | `Of(block)`: the block or its behaviour that answers for a megablock footprint, else null. | [Multiblock-Structures](Multiblock-Structures) |
| `ControlHold` | Keeps a held click on a moving control on that control while its box moves. | [Multiblock-Structures](Multiblock-Structures) |
| `IMotionSource` | Implemented by a principal's block entity or one of its behaviours to say what its machine is doing, so the boxes of its moving parts follow the drawing. | [Multiblock-Structures](Multiblock-Structures) |
| `IControlBoxSource` | Implemented by a principal's block entity or one of its behaviours to add selection boxes to controls the block declares. | [Multiblock-Structures](Multiblock-Structures) |
| `StructureFootprint` | Computes mega-block footprints (the `fillerOffsets` tables) from a compact description instead of listing every cell by hand. | [Multiblock-Structures](Multiblock-Structures) |
| `SymbolLegend<T>` | Maps a grid's symbols to whatever a caller resolves them into, with one duplicate-mapping rule and the "declared but never drawn" check every layout DSL needs. | [Multiblock-Structures](Multiblock-Structures) |

## Running a machine

A machine that works over time needs a server-side tick on a fixed interval, a gate saying whether it may run at all, and a decision about the game time it spent unloaded while the player was away. These types provide that lifecycle and leave you the work itself. The station types add the window a player loads and unloads the machine through, with slots that accept only what they should and an output slot nothing can be dropped into.

| Type | What it is for | Page |
| --- | --- | --- |
| `BEBehaviorProductionMachine` | The periodic work a machine does: a server-side tick on a fixed interval, gated each time by CanRunProduction, with a bounded `dt` and an opt-in replay of the game time the machine spent unloaded. | [Production-Machines](Production-Machines) |
| `BlockEntityMachineStation` | Base block entity for a machine the player works through a window: a container whose slots are declared as MachineSlotSpecs, plus the open/close handshake that keeps the server inventory in step with what the player sees. | [Production-Machines](Production-Machines) |
| `BlockEntityProductionMachine` | Base for a block entity whose whole reason to exist is periodic server-side production work - the standalone steam engines and their sub-machines. | [Production-Machines](Production-Machines) |
| `ShapeMotion` | Where a shape's clips and turns put its elements, as a matrix relative to rest, repeated from the game's animator with none running, so a server computes the place the client draws. | [Motion](Motion) |
| `MotionState` | What a shape is doing at one moment: the clips that play and the offsets on top of them. | [Motion](Motion) |
| `MotionClip` | One clip of a `MotionState`: its code, its frame and its weight. | [Motion](Motion) |
| `MotionOffset` | Degrees and voxels added to one element on top of the clips of a `MotionState`. | [Motion](Motion) |
| `BEBehaviorMotion` | The block entity behaviour that draws a machine's moving parts and what it carries, with no animator. | [Motion](Motion) |
| `MotionSetup` | What a machine hands `BEBehaviorMotion`: its state, values, attachments, textures and glow. | [Motion](Motion) |
| `MotionAttachment` | A mesh a machine carries, such as a piece on a bed. | [Motion](Motion) |
| `MotionTextures` | A machine's own texture source and the key its meshes are shared under. | [Motion](Motion) |
| `MotionHeat` | The glow of a work piece a machine carries, from its stack's temperature. | [Motion](Motion) |
| `MotionGlow` | How hot a moving part looks: a vertex glow level and a colour, or a work piece's temperature. | [Motion](Motion) |
| `ToolMount` | One seat a machine takes its tooling in, and the single answer to whether tooling is fitted, read alike by the machine's logic, its block info and its drawing. | [Production-Machines](Production-Machines) |
| `CraftByproduct` | A stack a craft sheds beside its product. | [Production-Machines](Production-Machines) |
| `CraftInput` | One input slot of a CraftOrder: the slot index, the input's name and the ingredient it takes. | [Production-Machines](Production-Machines) |
| `CraftOrder` | One way a station crafts: the inputs to lay, the button to press and the slots the product comes out of. | [Production-Machines](Production-Machines) |
| `CraftPlaceDefault` | The sound a construction stage plays for a paid material that has no place sound of its own. | [Construction](Construction) |
| `CraftSequence` | The labour for one grid recipe: an ordered list of steps and the byproducts the craft sheds. | [Production-Machines](Production-Machines) |
| `CraftSequenceGate` | Turns a grid recipe that has a CraftSequence away from every grid but its machine's; a station marks its own match with At, with the diagram in its slot when it has one. | [Production-Machines](Production-Machines) |
| `CraftSequenceLoader` | Reads the craft-sequence catalogue - every domain's `config/craftsequences/*.json` - and populates CraftSequenceRegistry from it. | [Production-Machines](Production-Machines) |
| `CraftSequenceProgress` | What one CraftSequenceRun.Hold did: nothing, the step held, a wait on the vice or on the outputs, a step finished or the craft made. | [Production-Machines](Production-Machines) |
| `CraftSequenceRegistry` | The merged catalogue of every craft sequence, keyed by machine and then by recipe; the first declaration for a recipe wins. | [Production-Machines](Production-Machines) |
| `CraftSequenceRun` | The labour a station drives for one CraftSequence: the step index, the hands each step needs, the tool wear a finished step costs and the bill, product and byproducts at the last step. | [Production-Machines](Production-Machines) |
| `CraftSequenceSet` | Every sequence one machine works, as a mod declares them. | [Production-Machines](Production-Machines) |
| `CraftStepsWork` | The `craftsteps` work schema: a job's steps, chips and teeth filed as a CraftSequence under its id and every alias, so the workbench drives a job exactly as it drove a grid recipe's sequence. | [Production-Machines](Production-Machines) |
| `IJobWorkSchema` | How one kind of machine reads the `work` part of its jobs: checks it, counts its steps and takes the accepted jobs into the machine's own run model. | [Production-Machines](Production-Machines) |
| `Job` | One job in the shared job format: the machine, inputs, outputs, byproducts, needs, how it is shown on the machine, a stable id with older names as aliases, and the machine's own `work` part. | [Production-Machines](Production-Machines) |
| `JobLoader` | Reads every domain's `config/jobmachines/*.json` and `config/jobs/**/*.json` into JobRegistry, refusing a malformed job by name, then invokes the code contributors. | [Production-Machines](Production-Machines) |
| `JobMachine` | A machine jobs run on: its key, the blocks that work it, its work schema and the seats it offers. | [Production-Machines](Production-Machines) |
| `JobNeeds` | What a job needs beyond its inputs: a tool, a tier, a torque, a temperature. | [Production-Machines](Production-Machines) |
| `JobPose` | Where a job's piece sits on its seat while worked and once made: origin, rotation and the made piece's rotation. | [Production-Machines](Production-Machines) |
| `JobProblem` | Why a job was refused: the job, the field at fault as a path from the file's root, and what is wrong with it. | [Production-Machines](Production-Machines) |
| `JobRegistry` | The merged catalogue of every machine and job; finds a job by id or alias, lists the jobs a block works, and resolves a job's stacks for a world. `Revision` goes up when its jobs are added or cleared. | [Production-Machines](Production-Machines) |
| `JobSeat` | A place on a machine that holds a piece: where and how a piece without a pose stands, the part that clamps it, the empty seat's selection boxes, the element it rides on, the piece's scale, whether it hangs between centres, the machine elements it hides and the axis its pieces are even along. | [Production-Machines](Production-Machines) |
| `JobShow` | How a job is shown on its machine: the seat, the pose, whether it is turned over, and the boxes of the blank and the made piece. | [Production-Machines](Production-Machines) |
| `JobStack` | One stack a job takes or makes, with the variants a wildcard input allows. | [Production-Machines](Production-Machines) |
| `JobTextSource` | The process text of every job: the Created by and Ingredient for lines, the tooltip line and the part-worked progress, in the same words a craft sequence gives. | [Production-Machines](Production-Machines) |
| `JobTooling` | One entry of a job's tooling list: the tool shown from a frame of the clip on. | [Production-Machines](Production-Machines) |
| `ResolvedJob` | A Job with its stacks resolved against a world: whether a stack is the piece it takes or the product it makes. | [Production-Machines](Production-Machines) |
| `CraftStep` | One gesture of a CraftSequence: a tool held for a time while a hand animation plays. | [Production-Machines](Production-Machines) |
| `CraftToolDefault` | What a held tool does at each stroke of a step that names no animation or sound of its own; the hammer's is vanilla's anvil swing and hit. | [Production-Machines](Production-Machines) |
| `EntityCraftEffects` | The effects of a held craft step played on an entity: its animation manager and a sound at its position. | [Production-Machines](Production-Machines) |
| `HandGrid` | The player's 3 x 3 crafting grid as a craft station's orders: every loaded grid recipe at most 3 wide and 3 high. | [Production-Machines](Production-Machines) |
| `ICraftEffects` | Where a CraftSequenceRun plays a held step: the animation at each stroke, the sound at each strike, and the stop when the hold ends. | [Production-Machines](Production-Machines) |
| `ICraftStation` | A block entity that crafts through its window and lists every order it crafts, so a runner can lay an order's bill, press its button and take the product. | [Production-Machines](Production-Machines) |
| `IProductionReadiness` | One answer to whether a machine may run its production process, published by whatever knows it: a multiblock's completed pattern, an RCC megablock's finished construction stages, a sub-machine's resolved master. | [Production-Machines](Production-Machines) |
| `ItemSlotMachineInput` | An input slot that accepts only stacks matching its predicate; a null predicate takes anything. | [Production-Machines](Production-Machines) |
| `ItemSlotMachineOutput` | A take-only output slot, so a finished piece cannot be overwritten by hand. | [Production-Machines](Production-Machines) |
| `MachinePorts` | Network-port access shared by every fixed machine that reads or feeds a block network through a connector face (boiler, engine, sub-machines, pumps, intake, converter, cowper). | [Production-Machines](Production-Machines) |
| `MachineSlotSpec` | What one slot of a machine station accepts. | [Production-Machines](Production-Machines) |
| `MachineStationInventory` | A machine station's inventory, built from the station's MachineSlotSpec array. | [Production-Machines](Production-Machines) |
| `ProductionProcess` | Drives the production process a machine carries, without naming the class that carries it. | [Production-Machines](Production-Machines) |
| `ProductionReadiness` | Reads the readiness a machine publishes. | [Production-Machines](Production-Machines) |
| `RecipeDiagram` | The diagram a grid recipe is keyed to: the key and its spend flag, the diagram as an ingredient, which items are diagrams, the recipes a diagram makes and where a product is made, and the load pass that hides station recipes from the handbook's Created by. | [Production-Machines](Production-Machines) |
| `DiagramUse` | One diagram recipe that makes a product: the station, the diagram item and the recipe. | [Production-Machines](Production-Machines) |

## Listing what a product takes

A product's handbook page lists its whole bill: the work by department, what is bought and what is kept once. The bill is read from the loaded recipes and registries by one reader for each kind of edge, and a mod adds a reader for its own machines and the melt of its own molten metal.

| Type | What it is for | Page |
| --- | --- | --- |
| `Bill` | Expands a product, or several as `BillHead`s with the `BillChoice`s that replace the default sources, into its whole bill with `Expand(world, code, count)` or `Expand(world, heads, choices)`, and lists the makers of a code with `Routes(world, code)`, those that need no melt, stations and tools included, first, and the items that answer a pattern with `Items(world, pattern)`: work by department, Stores, the items kept once and the left-overs, each need summed over every parent before it is rounded up to whole crafts, pours and jobs. A head that stands in another head's structure is counted once. `Forgings(world, code)` lists the smithing recipes that make a code, those of `game:` codes too, which a bill takes from Stores and `Routes` does not answer for. `RouteAt(world, code, number)` reads a way saved by its number before ways were named, and gives null where the ranking has since put another way at that number. | [Production-Machines](Production-Machines) |
| `BillChoice` | What a bill takes in place of a default, wherever it meets `Of`: a full code, to choose the way it is made, or a pattern, to choose the item that answers it; `Take` is a way of `Bill.Routes` or an item of `Bill.Items`, empty for the default. | [Production-Machines](Production-Machines) |
| `BillDepartment` | The department a line of a bill belongs to, in the order the work happens: Erecting, Bench, Machine shop, Mill, Smithy, Bloomery, Puddling, Foundry, Cupola, Blast furnace, Stores and Kept. | [Production-Machines](Production-Machines) |
| `BillEdge` | One way to make a code: what a craft yields, takes and where it is done, with the seconds at rated speed, the grid recipe behind it and an optional `Describe` that gives the notes of its Work line for a number of crafts. | [Production-Machines](Production-Machines) |
| `BillHead` | One product of a bill: a code and how many to make. The way it is made by is a `BillChoice`, which holds for that code wherever it appears in the bill. | [Production-Machines](Production-Machines) |
| `BillFor` | One line's need of another: the parent line's department, kind and code, what it adds to the child's need in the child's own unit, and for a line counted in units the parent's own count. | [Production-Machines](Production-Machines) |
| `BillInput` | One thing an edge takes or yields: a code, a quantity in items, litres or molten units, whether the craft spends it or only uses it, the recipe ingredient it was read from, and whether it is a block the structure stands on in its own cell, in which a product of that code ordered beside the structure is counted. | [Production-Machines](Production-Machines) |
| `BillLine` | One line of an expanded bill: its department, kind, code, count, the station or declaring block as text, the notes a Work line reads in place of its count, and the pieces and seconds of all its crafts. | [Production-Machines](Production-Machines) |
| `BillLineKind` | What a line of a bill says: Work, Store, Kept, Leftover, Any, MadeBy or NoRoute. | [Production-Machines](Production-Machines) |
| `BillMeltResult` | What melting a molten code costs: the lines of the melt, and the leaves it takes from Stores. | [Production-Machines](Production-Machines) |
| `BillNote` | A phrase a bill line carries beyond its code and count: a lang key and the numbers it takes before the line's station name. | [Production-Machines](Production-Machines) |
| `BillOption` | One of the sources a bill line may be switched between: its text in the player's language, whether the line is made so now, and the choices that switch to it. | [Production-Machines](Production-Machines) |
| `BillSources` | The registry of the bill's readers, `Register(key, source)`; of the melts of molten codes, `RegisterMelt`; of the block a station key prints as, `RegisterStation`; of the name a code or a pattern prints as, `RegisterName`; of the blocks a declared product is worked on, not made at, `RegisterWorkedBlock`; of the blocks another one is finished into where it lies, `RegisterFinishedBlock`; of the frame of a block no grid recipe makes because it is a change of another, `RegisterFrame`; and of what a structure takes on its laid cells after they stand, `RegisterFittings`. Emptied when a world starts loading. | [Production-Machines](Production-Machines) |
| `BillText` | The words of a bill: `Lines(world, bill)` gives each department's heading and lines with their items and the text the handbook's Bill section prints for them, a code that matches no collectible reading its code and the no-route phrase; `Ways(world, code)` names the ways to make a code that differ to a player; `Options(world, line, choices)` lists the sources a line may be switched between. | [Production-Machines](Production-Machines) |
| `BillTextLine` | One line of a bill as read: its department, the bill line (null for a heading), the items it shows and its text. | [Production-Machines](Production-Machines) |
| `BillUse` | Whether a craft spends an input (Consumed) or only uses it (Kept: a pattern, tool, diagram, fixture or machine, listed once whatever the batch). | [Production-Machines](Production-Machines) |
| `BillWay` | One way to make a code as read: the `Take` a `BillChoice` names it by, the place, and the material that tells it from the other ways of that place. | [Production-Machines](Production-Machines) |
| `IBillMelt` | Turns the molten units a bill's Foundry asks for into the work that makes them, once for each expansion, with the units summed and the units of each parent edge's pour beside them. | [Production-Machines](Production-Machines) |
| `IBillSource` | A reader of one kind of edge: lists every edge the loaded world offers, quantities as loaded. | [Production-Machines](Production-Machines) |

## Wiring a network

Pipes, wires and canals are a graph: which blocks join, what happens when a run is cut in two or two runs meet, how a node knows its orientation, what a chunk unload does to the run. One manager owns all of it. The types here are the two halves you meet - the graph model, and the block entities and blocks that sit in it - so your node only declares what it connects to and what flows.

| Type | What it is for | Page |
| --- | --- | --- |
| `BlockNetwork` | Abstract base for all live block-network instances. | [Block-Networks](Block-Networks) |
| `KeyedNetwork<TStore>` | Base for a network whose state is per `NodeKey`: it moves the store and the registered tables on a merge and a split. | [Block-Networks](Block-Networks) |
| `KeyedTable<T>` | One value per `NodeKey`, moved with its nodes. | [Block-Networks](Block-Networks) |
| `IKeyedStore<TStore>` | The node store of a `KeyedNetwork`. | [Block-Networks](Block-Networks) |
| `INetworkConnector` | A port: a face another network may couple to, on a block that is not itself a graph member - the lancashire boiler's water intake is one. | [Block-Networks](Block-Networks) |
| `INetworkFarNeighbours` | A block entity or behaviour that joins its cell to cells it shares no face with, as a belt does: the graph walk joins a pair only when both list each other. | [Block-Networks](Block-Networks) |
| `INetworkMember` | One cell's participation in a block network, as the graph walk sees it. | [Block-Networks](Block-Networks) |
| `INetworkNode` | Base interface for block entities that participate in a block network (gas pipes, molten canals). | [Block-Networks](Block-Networks) |
| `BEBehaviorNetworkMember` | One network membership held by a block entity: which network it joins and which faces it couples on. | [Block-Networks](Block-Networks) |
| `BlockEntityNetworkNode` | Base block entity for any block that is a node in a BlockNetwork (gas pipes, molten canals). | [Block-Networks](Block-Networks) |
| `BlockNetworkModSystem` | Graph manager for all block networks: node add/remove, BFS fracture detection, and per-tick dispatch. | [Block-Networks](Block-Networks) |
| `BlockNetworkNode` | Base class for `Block` types that auto-orient from the surrounding blocks of the same network to form a connected run. | [Block-Networks](Block-Networks) |
| `INetworkPlacementCheck` | A network type that can refuse a member before it is placed. | [Block-Networks](Block-Networks) |
| `BlockBehaviorExNetworkPlacement` | Refuses, on the server, a placement the block's network type would not take and sends the placing player the reason; `networkType` names the type and is the block's own network type when left out. | [Block-Networks](Block-Networks) |
| `BlockBehaviorHandAssembly` | Marks a block as hand-assembled; `ExBlockDef.HandAssembly` declares it first among a def's behaviours, with the tool, the fasteners, the optional cap, the fasteners one fit spends (`perFit`) and the optional take-off tool (`takeOff`) in `attributes.handAssembly`. | [Block-Networks](Block-Networks) |
| `HandAssemblySpec` | The tool, the fastener, the count per joint, the optional cap, the count per fit and the optional take-off tool (`TakeOff`; `TakeOffTool` is it, else the tool) a block declares under `attributes.handAssembly`. | [Block-Networks](Block-Networks) |
| `IHandAssemblyFaces` | Implemented by a hand-assembled block that joins by faces and is no network node: its open faces, its placements and what it joins on a face, for the rings and the line of the projection. | [Block-Networks](Block-Networks#placing-a-part-by-hand) |
| `IHandAssemblyPart` | Implemented by a block or block behaviour to refuse placements of its hand-assembled part, with a placement failure code. `LaidGhost` answers the preview's meshes for a block drawn by its cell or its neighbours. | [Block-Networks](Block-Networks) |
| `IHandFitTarget` | Implemented by a placed block that takes an item fitted onto it by hand and turns into another block: `FitResult` names the block the fit makes, for the ghost and before anything is spent, `FitGhost`, given the cell of the piece, may answer the fitted part alone for the ghost, and `Fit` makes the swap on the server. The def's `perFit` fasteners and its tool are asked first. A `failureCode` with a block refuses the fit: the ghost is shown red and nothing is sent. | [Block-Networks](Block-Networks) |
| `IHandFitCellTarget` | Implemented by the block of a megablock's principal that takes parts fitted by hand onto one of its cells: `Plan` says whether the held item fits at the aimed cell and what the fit costs (a `failureCode` with a plan refuses it and the ghost stays red), `Ghost` answers the meshes, and `Fit` makes the fit and may swap the block for another that keeps the fastener and the `BEBehaviorAssembled` records. It extends `IHandFitTakeOff`. |
| `IHandFitTakeOff` | Implemented by a block that lets one fitted part come off alone, whether it takes fits as `IHandFitTarget` or `IHandFitCellTarget`: `FittedAt` names what a fit already made gives back and `TakeOff` removes it. | [Block-Networks](Block-Networks) |
| `HandFitPoint` | The cell a hand fit was aimed at and the hit position inside it. | [Block-Networks](Block-Networks) |
| `HandFitCompanion` | An item a fit takes from the inventory besides the held one, by code and count. | [Block-Networks](Block-Networks) |
| `HandFitPlan` | The companions and the fasteners a fit costs beyond the held item, and in `Tool` the off-hand tool it needs when that is not the def's. | [Block-Networks](Block-Networks) |
| `HandFitMesh` | One mesh of a fit's ghost with its place in blocks from the principal's cell and an optional `Frame`, a rotation about the cell centre drawn in place of the block's own. |
| `ExCellFrames` | `Turn(from, to)`: the frame that carries a part standing on one face of a cell onto another, for `HandFitMesh.Frame` and `TurningPart.Frame`. | [Block-Networks](Block-Networks) |
| `HandFitRemoval` | What a fitted part gives back when it is taken off: the parts, the fasteners and, when it is not the fit's own, the tool the take-off needs. | [Block-Networks](Block-Networks) |
| `HandAssemblyCandidates` | The placements a held part offers at an aim, in stepping order, and the joints each makes. | [Block-Networks](Block-Networks) |
| `HandAssemblyTarget` | The cell a held part would fill for an aim, the face it leans on, and whether that face is a joint. | [Block-Networks](Block-Networks) |
| `HandAssemblyEvents` | `OnFilled(api, handler)`: calls the handler on the server with the player and the cell after hand assembly fixes a part into it, because the placed-block event does not fire for a part set by hand. | [Block-Networks](Block-Networks) |
| `AssemblyCandidate` | One placement of a held part: its variant, token, turn, arms, open arms and joints. | [Block-Networks](Block-Networks) |
| `BEBehaviorAssembled` | The block-entity behaviour that holds what hand assembly records on a placed part. | [Block-Networks](Block-Networks) |
| `BlockEntityAssembled` | The block entity of a hand-assembled block that is not a network node. | [Block-Networks](Block-Networks) |
| `NetworkFaces` | Whether the block beside an opening shuts it: a solid face toward the pipe, never a structure cell. | [Block-Networks](Block-Networks) |
| `NetworkMembership` | Finds which network a cell belongs to. | [Block-Networks](Block-Networks) |
| `NetworkFamily` | A network type as `Register` takes it: its factory, state, chunk rule and step interval. | [Block-Networks](Block-Networks) |
| `NetworkRoles` | Finds what plays a part on a node: the block entity, or a behaviour on it. | [Block-Networks](Block-Networks) |
| `NetworkState` | How a network type holds its state: pool, cell or keyed. | [Block-Networks](Block-Networks) |
| `NetworkStep` | One step of a `BlockNetwork`: the accessor, the seconds and game hours it covers and the graph. | [Block-Networks](Block-Networks) |
| `NodeKey` | Identity of one node in a network that holds several nodes per cell: a cell position and a slot. | [Block-Networks](Block-Networks) |
| `NodeCrossing` | A point on a cell face where a node can join another: the face centre or the spot beside one of the face's edges. | [Block-Networks](Block-Networks) |

## Loading a catalogue

A catalogue is data a mod ships as JSON that another mod can extend without touching code: process routes, material roles, pipe and canal media, storage occupancy. The loaders here read every domain's files, merge them, invoke the code contributions JSON cannot express, and report which asset failed rather than swallowing it. Reach for them when your own content is a table other mods should be able to add rows to - [Extending Processes](Extending-Processes) works one through end to end.

| Type | What it is for | Page |
| --- | --- | --- |
| `AssetCatalogueLoader` | Reads every domain's `config/<mine>/*.json` under a path into a typed object and tells the caller what failed - the plain primitive `ContributedCatalogueLoader<TSet, TRegistry>` builds on. | [Extending-Processes](Extending-Processes) |
| `AssetCatalogueLoader.ReadResult<T>` | One path's read: the parsed items, their sources, the file count, and one error per asset that did not parse. | [Extending-Processes](Extending-Processes) |
| `CatalogueContributors` | Code contributions to one catalogue, re-invoked after every load so a C# entry survives the clear that precedes each AssetsFinalize read. | [Extending-Processes](Extending-Processes) |
| `CatalogueLoadReport` | One catalogue's load outcome: files read, entries accepted, and the errors, each naming its asset. | [Extending-Processes](Extending-Processes) |
| `ContributedCatalogueLoader<TSet, TRegistry>` | The base every hand-parsed catalogue with C# contributors derives from: read, audit keys, parse once, merge, invoke contributors, report. | [Extending-Processes](Extending-Processes) |
| `ProcessExtensions` | The public C# route into the process route registry, for a mod that computes a spec at load or is happy to take a hard dependency on exlib. | [Extending-Processes](Extending-Processes) |
| `ProcessItemEmitter` | Builds an ExItemDef for every stopping point in the stage catalogue, injected through the same path `MetalFamilyEmitter` uses for metal families. | [Extending-Processes](Extending-Processes) |
| `ProcessItemRenames` | Rewrites held stacks of a stage product that has been renamed, from the `formerCodes` the stage declares. | [Extending-Processes](Extending-Processes) |
| `ProcessRoute` | One stock family's route of ProcessStages - every state that family can be worked into, across every machine family that works it. | [Extending-Processes](Extending-Processes) |
| `ProcessRouteLoader` | Reads the stage catalogue - every domain's `config/processroutes/*.json` - and populates ProcessRouteRegistry from it. | [Extending-Processes](Extending-Processes) |
| `ProcessRouteRegistry` | The merged catalogue of every ProcessRoute in the world, keyed by stock family. | [Extending-Processes](Extending-Processes) |
| `ProcessStage` | One state of a piece part-way through a sequence process: the thickness it sits at, the shape element that draws it, the machine families that accept it, and the item code it becomes when it is a stopping point. | [Extending-Processes](Extending-Processes) |
| `SpecSchema` | The versioning contract every spec attribute carries. | [Extending-Processes](Extending-Processes) |
| `MaterialRoleCatalogue` | The `config/materialroles.json` file shape: one `materials` array of role entries, like LiquidCatalogue. | [Extending-Processes](Extending-Processes) |
| `MaterialRoleDef` | One material-role assignment: the data a machine reads to classify a flux, fuel, ore, scrap or charge item. | [Extending-Processes](Extending-Processes) |
| `MaterialRoleLoader` | Populates MaterialRoleRegistry at `AssetsFinalize`: clear, overlay every domain's `config/materialroles.json`, then invoke the registered code contributors that cover the mod-gated registrations JSON cannot express. | [Extending-Processes](Extending-Processes) |
| `MaterialRoleRegistry` | Process-wide catalogue of material-role assignments (MaterialRoleDef), consulted to tell flux, fuel, ore, scrap and charge apart. | [Extending-Processes](Extending-Processes) |
| `ExLiquids` | Process-wide catalogue of pipe and canal media (LiquidDef) and the single IMediumTaxonomy the pipe network reads. | [Block-Networks](Block-Networks) |
| `IMediumTaxonomy` | Medium policy the pipe network consults instead of hardcoded medium strings, injected like IPipeVentStrategy. | [Block-Networks](Block-Networks) |
| `LiquidCatalogue` | The `config/liquids.json` file shape: one wrapper object carrying the medium entries. | [Block-Networks](Block-Networks) |
| `LiquidCatalogueLoader` | Populates ExLiquids at `AssetsFinalize`: re-seed the built-ins, overlay every domain's `config/liquids.json`, invoke the code contributors; an entry is owned by the mod whose domain its file came from, and replacing a built-in medium (owned by `exlib`) or another mod's logs a Warning. | [Block-Networks](Block-Networks) |
| `LiquidDef` | One pipe or canal medium descriptor: the data the network's compatibility, priority and phase-change logic reads in place of hardcoded medium strings. | [Block-Networks](Block-Networks) |
| `LiquidPhase` | Phase of a pipe/canal medium: gases share one mixable family, while a liquid mixes only with the same liquid. | [Block-Networks](Block-Networks) |
| `BayLayout` | A row of storage cells filled by occupants of declared length: three one-cell stacks, a two-cell stack beside a one-cell one, or a single three-cell stack all fill a row of three. | [Registries](Registries) |
| `BayOccupancy` | How many bay cells a stack of one item occupies. | [Registries](Registries) |
| `BayOccupancyLoader` | Reads the bay-occupancy catalogue - every domain's `config/bayoccupancy/*.json` - and populates BayOccupancyRegistry from it. | [Registries](Registries) |
| `BayOccupancyRegistry` | The merged catalogue of what every item occupies, keyed by store. | [Registries](Registries) |
| `BayOccupancySet` | One file's worth of occupancy rules, plus the store they are for. | [Registries](Registries) |
| `BayRun` | One occupant of a bay row: the cell its run starts at and how many cells it spans. | [Registries](Registries) |

## Helpers

The small things a machine ends up writing for itself: horizontal rotation math, a side check, particles and sounds, counting what a player is carrying, formatting a measurement for the look-at HUD, caching a tesselated mesh, hiding content behind a config gate. None of it is required to use exlib. Each entry is a few lines you do not have to get right a second time.

| Type | What it is for | Page |
| --- | --- | --- |
| `AnimatorKeys` | The key a block's animator is cached under in the client's animator cache: its shape's asset path and its overlays', joined by `+`. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `BEBehaviorClipActions` | A block-entity behaviour registered as `ClipActions` that draws a block on the client through the motion layer and moves each framed clip toward the target its synced state sets, plays the picked clip of a play group and runs a run clip at the rate its state gives; `SetTarget`, `Play` and `Run` do the same from code, and `Claim` leaves the build and the drawing to a `ConstructedAnimator`. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ClipAction` | One clip action a block declares in `attributes.clipActions`: its clip, pose, state key, help lines, seconds and parts; `ExBlockDef.ClipAction` and `ExBlockDef.ClipActionByType` write it. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ClipActions` | The clip actions one block declares, read for its variant with `Of(Block)` and filled from its shape with `Resolve(Shape)`. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ClipPose` | How a clip is shown: held at a frame, played once, run in a loop or locked to an axle angle; a lock is refused until it is built. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExBlockAccess` | Typed block-entity lookups over `IBlockAccessor`: at a position, one step to a neighbour, or every matching neighbour around a position. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExChunkData` | Typed per-chunk side-band data over `IWorldChunk.GetModdata`/`SetModdata`, keyed `{domain}:{key}`. | [Migrations-and-Healing](Migrations-and-Healing) |
| `ExContentGate` | Config-gated "disable this content" toggle: hides registered blocks and items from the creative inventory and handbook. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExCoursePreview` | Client aiming preview: tints the cells a click would change and the cells that refuse it in two colours through one highlight slot, recomputed only when the selection or the held item changes. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExCreativeTabs` | Registers a mod's custom creative-inventory tab with the internal vanilla tab list. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExDrops` | Gives a player a stack and drops what found no room; where to spawn a stack that is to come to rest on a block, clear of the collision boxes of its cell. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExHighlightSlots` | Process-wide handout of distinct `world.HighlightBlocks` slot ids, so two features never collide by picking the same literal by hand. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExInfo` | `GetBlockInfo` line-builders: a plain `Lang.Get` line, the same guarded by a condition, a measured value folded through `ExMeasure`, and an indented line the info box is wide enough for. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExInteraction` | Builds an `Interaction` from an interact handler's own arguments. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `Interaction` | What a click carried - held stack, tool, sneak, face, side - without deciding which side acts on it. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExInventory` | Shared inventory queries for machine costs: counting and consuming player items that match a predicate, over either the whole inventory or the hotbar only. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExItems` | Shared item-stack lookups for interaction help. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExMeasure` | Display-unit formatting shared across the mods. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExMesh` | Small shared helpers for hand-tesselated block meshes. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExChunkMesh` | Meshes an item for a chunk's terrain pool, its textures taken onto the block atlas. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExMeshCache` | Shared cache for tesselated block-entity meshes, keyed by everything that changes the mesh. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExNotice` | A one-line message at the error line's place in the parchment colour of discovery text, for what a player was told rather than refused: `Send` from the server, `Show` on the client; a new line replaces the old at once, and each stays about five seconds. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExOrientation` | Horizontal rotation math shared by the mod family's oriented blocks. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExOrientation.SegmentedCode` | A block code's path split on `-`, for code that indexes or rewrites one dash-segment at a time and rejoins the rest unchanged. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExOrientationScheme` | One declared set of orientation tokens, plus the rotation rule that set implies. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExOrientations` | The named orientation schemes every mod declares against, so a block references a set instead of listing states inline. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExShapeElements` | Prunes a loaded Shape to a chosen set of element paths, or strips them (`Without`, the complement) - the mesh-side counterpart of a blocktype's `selectiveElements`, for a block entity that decides which parts to draw at runtime (a hearth showing only the pigs actually charged on it). | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExSide` | The `Api.Side == EnumAppSide.X` / `World.Side == EnumAppSide.X` check every machine writes by hand. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExTree` | Helpers for reading values a block entity persisted into its attribute tree. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `HeatGlow` | The curve of how hot things look: the vertex glow, incandescence colour, 50 C band and block light of a temperature. | [Heat-Glow](Heat-Glow) |
| `HeatShader` | Sets the shaders of a live draw to show heat: a surface or stream of metal, and a work piece. | [Heat-Glow](Heat-Glow) |
| `HeatShape` | One reading of the heat of a shape's declared parts, or of one heat over a whole shape: the key such a mesh is cached under, and the glowing copy of the shape. | [Heat-Glow](Heat-Glow) |
| `HeatTextures` | Block-atlas textures heated to a band, made on first use, for meshes in a chunk. | [Heat-Glow](Heat-Glow) |
| `IDrawsShape` | A block entity that tessellates a shape of its own in place of its block's, so the setup scene dump and its renderer draw what the game draws. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `IGlowsWithHeat` | A block entity that answers the temperature of the parts its block declares in `heatGlow`. | [Heat-Glow](Heat-Glow) |
| `HandbookControl` | One control of a machine for `IHandbookOperatingHelp`: the lang code of its shown name (null for a control with no settled name, whose lines carry no prefix) and its interactions. | [Production-Machines](Production-Machines) |
| `IHandbookOperatingHelp` | Implemented by a block or one of its block behaviours to state how the player operates it: the controls listed in the Operating section of its handbook page, each as its interactions' hotkeys, mouse button and action text. | [Production-Machines](Production-Machines) |
| `ExVariantCodes` | A block's or item's code with one or more variant groups replaced, built from the whole code where vanilla's `CodeWithVariant` keeps only the first dash-segment. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExWorldData` | Typed per-world side-band data over `ISaveGame.GetData`/`StoreData`, keyed `{domain}:{key}`. | [Migrations-and-Healing](Migrations-and-Healing) |
| `FastForward` | The state of the fast-forward frame running on this thread: whether a replay step is running and the calendar time it stands at (`Replaying`, `CursorHours`), and whether a block entity's group has a member away (`IsFrozen`). | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `FastForwardMode` | How a production machine takes part in the fast-forward: `Replay`, a member of its group, `Off`, no member, or `Loaded`, no member and working only while loaded, the default for a mod compiled against an exlib older than 0.9.0. | [Production-Machines](Production-Machines) |
| `BEBehaviorFastForward` | Makes a block entity's server tick a member of its fast-forward group: the tick stands aside while the group replays or is frozen, and the replay steps it for the game time its real ticks did not cover. | [Fast-Forward](Fast-Forward) |
| `IFastForwardMember` | A block entity or behaviour whose tick the replay steps: the step, its interval, the positions it reads straight from the world, and whether it has a timer running. | [Fast-Forward](Fast-Forward) |
| `GameTime` | Advances a machine on game time (the world calendar) rather than real time. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `GameClockCursor` | Remembers the last calendar hour a block entity saw and returns the game hours elapsed since, saved and loaded through its tree. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ClientFrame` | The frame time a render-frame handler integrates, held at zero while the game is paused. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `GraceTimer` | Accumulator for the "hold a condition for N seconds, then fire once" idiom used by boiler over-pressure and choke, engine over-pressure and pipe burst grace. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ItemViewKind` | The kind an item or block's views are laid out as: read from the drawn box of its shape, or declared as `attributes.itemViews.kind`. | [Item-Views](Item-Views) |
| `ItemViews` | Computes an item's slot, third-person hand and ground transforms and held clips from its drawn shape, for a collectible or a composite shape and kind, copied from the vanilla item its kind follows; a block keeps the game's block rotations with its origins on the drawn box, and a mod item that draws a game item's shape takes that item's views unless it has any `attributes.itemViews` key other than `held`. | [Item-Views](Item-Views) |
| `ItemViewSet` | The views `ItemViews.Compute` returns: kind, slot, hand and ground transforms, held clips, the drawn box in its lay frame, the grip and whether the hold is hidden. | [Item-Views](Item-Views) |
| `TongPose` | Where a piece drawn from its own mesh sits in the tongs; made by `TongViews.PoseOf` and worn by `TongViews.Hold`. | [Item-Views](Item-Views) |
| `TongViews` | Lays a piece between the jaws of the game's tongs: a collectible whose drawn mesh is not its static shape calls `Hold` from `OnBeforeRender` with the `PoseOf` that mesh. | [Item-Views](Item-Views) |
| `MeasurementSystem` | The unit system used when formatting measurements for the look-at HUD / block info / handbook. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ISurfaceSource` | A block whose renderers read surface files; each use it returns is checked once the assets are loaded. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `MotionLight` | The light of one moving thing, read again only when the thing changes cell or the light of its chunk changes; in an opaque cell, the light of the nearest clear cell of the machine. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `MotionView` | What a client's player sees of a moving thing: `Sees` for the frustum and range of the pass being drawn, `Paused` for the distance at which moving parts stand still. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ShapeSurfaces` | The surfaces of the loaded world's shapes, read from `surfaces/` after the asset patches. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceAsset` | The surfaces of one shape as its file holds them: regions and forms by name. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceAxis` | A region's upright axis and the heights it is rolled and turned back about. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceContext` | The values, regions, forms and element paths a surface file is checked against. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceException` | A surface file that is missing or fails its check, with the file and the field. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceFill` | How a region's surface stands at a fill level: a rise, a travel, levels or steps. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceForm` | A named set of numbers and words a block's code builds geometry from. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceFormFields` | The numeric and text fields a block's code reads of one form. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceLoader` | Parses and checks a surface file, names the file of a shape and expands an indexed element path. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceRegion` | One surface of a shape: the elements or boxes it covers and what it varies with. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceSlope` | The heights an inclined surface gains at its two ends along z. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceTaper` | A round vessel's inner wall that a surface is narrowed to. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceUse` | One shape's surfaces as a block reads them: the shape, the context and the file. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SurfaceRenderer` | Base for renderers that draw a flat, textured horizontal surface (a liquid line) inside a block: boiler water, molten metal in canals, taps and molds. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `StreamRenderer` | Base for renderers that draw a still, thin falling column of liquid from a lip point to a landing height, necked from the spout's opening and spread where it lands, turned with the block, while its `Visible` field is true. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ScrollingMeshRenderer` | Draws a mesh in a block's cell with its own repeating texture scrolled along one texture axis at a `Speed` in texture lengths a second, settable every frame: a running belt or chain. `Advance` and `Offset` are the pure scroll. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ScrollAxis` | The texture coordinate, `U` or `V`, a `ScrollingMeshRenderer` scrolls. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ToggleAnimator` | Rendering helper for a block entity that animates through BEBehaviorAnimatable and BlockEntityAnimationUtil but is not raised via RightClickConstructable (`ExpandedLib.Blocks.ConstructedAnimator` is the constructed equivalent). | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExChunkMesh` | Meshes a collectible for a chunk's terrain mesh pool, taking its textures onto the block atlas. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExNotice` | A one-line message where the game's error line sits, for what a player was told rather than refused. | [Helpers-and-Renderers](Helpers-and-Renderers) |

## Extending Industry

The systems the family mods are made of, in a separate assembly and package, `exlib.industry.dll` / `ExpandedLib.Industry`, referenced alongside `ExpandedLib` by a mod that wants them: gas and liquid pipes, molten metal, mechanical-power ports for mega-blocks, metal descriptors, casting stations, stock forms and a process heat balance. Reference it when your blocks carry gas, liquid, metal or shaft power, and leave it out otherwise.

It is public and reusable, but it is the family's content layer rather than the framework: it changes without notice, and the one-release deprecation promise above does not cover it.

### `ExpandedLib.Industry.Pipes`

Gas and liquid runs: the pipe block and block entity you derive from, and the contracts a pipe opts into - burstable under pressure, throughput-limited, drawn on by a chimney.

| Type | What it is for | Page |
| --- | --- | --- |
| `BlastMain` | An air main's ledger, the blowers' side: offers, back pressure and the main's resistance along its path. | [Block-Networks](Block-Networks#air-mains) |
| `BlastOperatingPoint` | The `p = K Q^2` law of a furnace's tuyeres and the loss of a main. | [Block-Networks](Block-Networks#air-mains) |
| `BlockEntityPipe` | Block entity for all pipe blocks. | [Block-Networks](Block-Networks) |
| `BlockEntityPipePassthrough` | Block entity for the pipe passthrough: a plain pipe node, used as a gas consumer by adjacent machines. | [Block-Networks](Block-Networks) |
| `BlowerReadout` | The block info line of a finished blower: idle, blowing or blocked. | [Block-Networks](Block-Networks#air-mains) |
| `BlockPipe` | The base pipe block: a self-orienting node of the unified "pipe" network. | [Block-Networks](Block-Networks) |
| `BlockPipePassthrough` | Passthrough pipe: carries gas straight through a wall. | [Block-Networks](Block-Networks) |
| `ChimneyVent` | Pipe-network vent strategy: a vanilla chimney capping the top connector of an IChimneyVentable node draws gas out of the run and puffs smoke. | [Block-Networks](Block-Networks) |
| `FlowBore` | A bore class of the physical pipe network: real bore, working and burst pressure, span, friction, joint and wall. | [Block-Networks](Block-Networks) |
| `FlowBores` | Registry of the physical network's bore classes, keyed by pipe tier and class. | [Block-Networks](Block-Networks) |
| `IBurstablePipe` | A pipe-network block that can fail under over-pressure. | [Block-Networks](Block-Networks) |
| `IChimneyVentable` | Marker for a pipe-network node whose open top connector may be drawn through by a vanilla chimney, which acts as a sink rather than a leak. | [Block-Networks](Block-Networks) |
| `IPipeNode` | A block entity that participates in the pipe network as an addressable node: gas or liquid can be injected (TryProduce) or withdrawn (TryConsume) at its position, and the network's medium, temperature, pressure and volume can be read. | [Block-Networks](Block-Networks) |
| `IPipeDraught` | A pipe-network node's block entity that draws its run up a stack; PipeNetwork.HasDraught counts it as draught, as it does a chimney. | [Block-Networks](Block-Networks) |
| `IPipeEndRule` | Implemented by a pipe node block that decides itself what shuts its open ends. The end of a node block without it is shut by any block but air. | [Block-Networks](Block-Networks) |
| `IPipeVentSource` | A pipe-network node block that supplies its own IPipeVentStrategy, in place of the one the "pipe" network factory registered. | [Block-Networks](Block-Networks) |
| `IPipeVentStrategy` | Optional per-network strategy for gas vents: open connectors that draw gas away as a sink rather than leaking it, such as a chimney capping a vertical pipe. | [Block-Networks](Block-Networks) |
| `IThroughputLimitedPipe` | A pipe-network block that limits how much can move through a run per second. | [Block-Networks](Block-Networks) |
| `PipeFaceClass` | What a pipe node's face is: a vent, air, a structure cell, a solid block or another block. | [Block-Networks](Block-Networks) |
| `PipeFaces` | Classifies one face of a pipe node into a `PipeFaceClass`, the vent strategy first. | [Block-Networks](Block-Networks) |
| `PipeNetwork` | Concrete BlockNetwork for the pipe system; `VentFor` answers the vent strategy that serves a node. | [Block-Networks](Block-Networks) |
| `PipeNetworkState` | Live state of a pipe run. | [Block-Networks](Block-Networks) |
| `PipeReadout` | The lines a pipe shows of its run, for a machine that is no pipe itself. | [Block-Networks](Block-Networks#air-mains) |

### `ExpandedLib.Industry.Molten`

Molten metal as a medium that flows: the per-cell store a block entity holds, the canal network that moves it between cells, and the chisel interaction that recovers it once it has set.

| Type | What it is for | Page |
| --- | --- | --- |
| `ArrivalHeat` | The temperature a `MoltenHold` takes when metal arrives in one that is not empty: the mean, or the arriving one for the same metal. | [Block-Networks](Block-Networks) |
| `BEBehaviorMoltenCell` | One molten-metal cell as a composable block-entity behaviour: holds a single cell's metal (amount, type, temperature) and the per-cell operations the molten system drives, so any block entity can be an IMoltenCell by composition, including a mega-block footprint cell hosted through IFillerHostedBehavior. | [Block-Networks](Block-Networks) |
| `BEBehaviorPipeFlowCell` | One cell of a physical pipe run as a block-entity behaviour: the run builds its node from the cell's bore class and the cell saves it. | [Block-Networks](Block-Networks) |
| `BlockBehaviorMoltenBurn` | Marks a block as a molten holder: an entity touching its top face while the hottest metal in it is at or over `MoltenBurnMinTemperature` takes a burn, and land creatures path round it; attached by the load scan or declared as `MoltenBurn`. | [Block-Networks](Block-Networks) |
| `ChiselOutcome` | What a chisel and hammer click resolved to on an IChiselableMolten holder. | [Block-Networks](Block-Networks) |
| `IChiselableMolten` | A block entity holding molten metal that, once solidified and cooled, can be chipped out with a chisel and hammer instead of breaking the whole block (canal cells, the puddle, the shank ladle, hearth metal); `CanBreakOut` is true for set content of any temperature, which a crowbar breaks out through `MoltenBar`, and defaults to false. | [Block-Networks](Block-Networks) |
| `IMoltenCell` | The per-cell contract the MoltenNetwork flow driver needs from each molten-canal block entity: stored metal (amount, type, temperature), capacity, the two flow-blocking latches, and two capability flags that stand in for concrete block-entity type checks - a flow source (the canal start, where the distance-from-start BFS roots) and a drain fitting (the canal tap) that takes the whole difference and ignores a rule's gap floor, so a run can empty completely - and, through FlowRules, the cell's own MoltenFlowRules. | [Block-Networks](Block-Networks) |
| `IMoltenFillable` | A collectible that carries molten metal as a held stack and can be filled in the hand without a furnace; `/exmod molten` fills the player's active item through it, and iiex's canal tap parks it and fills it. | [Block networks](Block-Networks) |
| `MoltenSinks` | Resolves the `ILiquidMetalSink` a pour at a cell lands in: the block's own, or a structure filler cell's principal's, with the offset of the cell from it. | [Commands](Commands) |
| `IMoltenHeld` | A block entity or behaviour that lists the `MoltenHold`s it keeps metal in; `BEBehaviorMoltenCell` implements it. | [Block-Networks](Block-Networks) |
| `IMoltenPuddle` | The block entity of a puddle: its cell and the share of the metal a break gives back. | [Block-Networks](Block-Networks) |
| `IMoltenPuddleBlock` | A block `MoltenSpill` places for spilled metal, or for slag. | [Block-Networks](Block-Networks) |
| `IMoltenStreamSource` | A block entity that pours from the spout its block declares: whether it pours and where the stream lands. | [Block-Networks](Block-Networks) |
| `IMoltenSurface` | A block entity that reports the temperature of the hottest metal it holds on its top face, including a parked ladle or mould, and whether that content is liquid; read by the burn and the break guard in place of its cells. | [Block-Networks](Block-Networks) |
| `CrowbarHold` | The hold of every crowbar verb, timed as vanilla's crowbar on a support beam: one second (0.1 s in Creative mode), acting on release after half a second. `Claim` checks the crowbar in hand and the land claim, `Holding` and `Released` give the timing, `PlayBreak` plays the sound of what comes off at the cell on the server, and `Help` is the right-mouse interaction hint advertising every crowbar item. | [Block-Networks](Block-Networks) |
| `ICrowbarVerb` | A block a crowbar acts on; `CrowbarActs` says whether a use at a cell would act now. A held crowbar aimed at such a block, with the right mouse down, plays its own use animation, as on a support beam, where vanilla plays `interactstatic`. | [Block-Networks](Block-Networks) |
| `MoltenBar` | The crowbar interaction shared by every IChiselableMolten holder: a one-second hold breaks out the struck cell and the set cells of the same metal joined directly to it, up to `MoltenBarCells` (3), whatever their temperature; the drops spawn at their cells and the bar wears one per cell. A holder's block calls `Start`, `Step` and `Stop` from its interact overrides, runs on `CrowbarHold`, and shows `Help`; `Acts` is the `ICrowbarVerb.CrowbarActs` of a holder block. | [Block-Networks](Block-Networks) |
| `MoltenBreakGuard` | Refuses the ordinary break of a molten holder whose content is liquid, listening on the server's break event; a sneaking or Creative break and a set holder go through. | [Block-Networks](Block-Networks) |
| `MoltenBurn` | The burn of standing on a molten holder: `Apply` deals `MoltenBurnDamage` Fire damage at most once a second per entity while the metal is at or over `MoltenBurnMinTemperature`, liquid or set. | [Block-Networks](Block-Networks) |
| `MoltenCellHost` | Addressing molten cells on a block entity that hosts more than one. | [Block-Networks](Block-Networks) |
| `MoltenCharge` | A body of molten metal held inside a machine or fitting: a temperature-tracked ItemStack carrier identifying the metal and its heat, plus a unit count. | [Block-Networks](Block-Networks) |
| `MoltenChisel` | The chip-solidified-metal-out interaction shared by every IChiselableMolten holder (canal cells, the puddle, the shank ladle, hearth metal): tool gating, not-ready feedback, the recovered drop, tool wear and sound. | [Block-Networks](Block-Networks) |
| `MoltenContents` | Round-trips the metal a carried barrel or tool-mold item holds through the stack's `blockEntityAttributes` tree. | [Block-Networks](Block-Networks) |
| `MoltenFlowRules` | How metal crosses a connection between two molten cells, returned by IMoltenCell.FlowRules: the rate in metal units per tick, the smallest gap that moves metal, whether a receiver farther from the flow source takes the whole difference, and whether the cell's up and down faces carry metal. A connection applies rules only when both of its cells return them. | [Block-Networks](Block-Networks) |
| `MoltenHold` | The metal one holder keeps: a bottom layer with slag over it, their temperature, and whether they have set; knows no block or world. | [Block-Networks](Block-Networks) |
| `MoltenHoldKeys` | The tree keys an owner saves its `MoltenHold` under. | [Block-Networks](Block-Networks) |
| `MoltenHolders` | Finds the blocks that hold molten metal (a molten entity class, a hosted cell, a structure filler) and gives each the burn behaviour at load. | [Block-Networks](Block-Networks) |
| `MoltenMetal` | Single source of truth for treating an ItemStack as a carrier of molten metal: creating the temperature-tracked stack, reading/writing temperature, classifying thermal state, the incandescent block-light scale, and player-facing metal/state formatting. | [Block-Networks](Block-Networks) |
| `MoltenNetwork` | Concrete BlockNetwork for the molten-canal system. | [Block-Networks](Block-Networks) |
| `MoltenState` | Coarse thermal state of a metal stack relative to its melting point. | [Block-Networks](Block-Networks) |
| `MoltenRenderer` | The glowing metal surface inside canals, taps and barrels. | [Block-Networks](Block-Networks) |
| `MoltenSpill` | Where liquid metal that leaves its holder lands: a puddle on a solid floor, nowhere over air or water. | [Block-Networks](Block-Networks) |
| `MoltenSpout` | A block's `moltenSpout` attribute: the lip, the landing and the stream's size. | [Block-Networks](Block-Networks) |
| `MoltenStream` | The pouring state of one spout and the column, trough surface and sparks that show it. | [Block-Networks](Block-Networks) |
| `MoltenStreamRenderer` | Draws the column a spout pours, in the poured metal's texture and glow. | [Block-Networks](Block-Networks) |
| `MoltenSurfaceRenderer` | Draws the glowing metal surface over a footprint of boxes, rising with its fill ratio, and a vertical face of metal down to a joined surface that stands lower; `BindMetalTexture` sets a metal's texture for any renderer, and `HeatShader.Surface` its glow. | [Extending-Processes](Extending-Processes) |
| `MoltenThermalChange` | What `MoltenHold.UpdateThermal` changed: nothing, the temperature, or the metal set. | [Block-Networks](Block-Networks) |
| `SpillFloor` | What a spill lands on, by the block attribute `spillFloor` or the block's material, and with it the share given back. | [Block-Networks](Block-Networks) |

### `ExpandedLib.Industry.MechanicalPower`

The shaft-power side: the port a mega-block hosts on one footprint cell so an axle has something to couple to, and the producer, consumer and storage roles a node takes on an energy run.

| Type | What it is for | Page |
| --- | --- | --- |
| `BEBehaviorMPFillerPort` | A minimal mechanical-power node a mega-block hosts on one of its invisible footprint cells (see StructureFillers / IFillerHostedBehavior), giving the MP network a participant at the cell where an axle couples - the principal block, two cells away, cannot accept power at that face. | [Block-Networks](Block-Networks) |
| `BEBehaviorMPSubmachineBase` | Shared base for a mechanical-power node whose block renders a static body plus a vanilla-spun axle. | [Block-Networks](Block-Networks) |
| `BEBehaviorMpDrive` | A machine's place on an "mpshaft" run, added in its block entity's constructor; with its drive cell on another cell it joins no node and only reads the run there. | [Block-Networks](Block-Networks) |
| `BEBehaviorMpDrivePort` | The membership of a machine's port on a footprint cell, which couples only while the principal's `DriveOpen` is true. | [Block-Networks](Block-Networks) |
| `DriveClip` | A clip a drive shaft plays: its frames and how far the shaft turns in one pass of them. | [Block-Networks](Block-Networks) |
| `DrivePose` | The one function from a drive shaft's angle to the pose of what it drives: the turn sense for the block's rotation, the clip's phase and frame, and how far the drive turns to a frame. Uses no game types, so server, client and editor agree. | [Block-Networks](Block-Networks) |
| `DrawnAxis` | An axis of a shape's own frame, as a drawn shaft lies before the block turns it. | [Block-Networks](Block-Networks) |
| `IMpDriveHost` | A machine whose port on a footprint cell couples only while its `DriveOpen` is true. | [Block-Networks](Block-Networks) |
| `MpDriveJoin` | Rebuilds an `IMpDriveHost`'s run from its port's cell when `DriveOpen` changes. | [Block-Networks](Block-Networks) |
| `IMpEnergyConsumer` | A node that loads the run: a heavy machine such as a rolling pass, hammer or crusher. | [Block-Networks](Block-Networks) |
| `IMpEnergyDirection` | A node that knows which way the run turns. | [Block-Networks](Block-Networks) |
| `IMpEnergyLink` | A block that joins two runs turning at different speeds without being a node of either: a frame, a belt, a clutch. | [Block-Networks](Block-Networks) |
| `IMpEnergyLinkSource` | A block that will own links once placed, so the "mpshaft" network can try their joints before the block entity exists. | [Block-Networks](Block-Networks) |
| `BEBehaviorMpClutch` | A friction clutch between two runs of an "mpshaft" network: engaging brings the clamp on over `MpClutchRampS`, it carries the clamp's torque while the sides differ and locks when they meet; released it joins nothing. | [Block-Networks](Block-Networks) |
| `BEBehaviorMpOverrun` | An overrunning coupling between two runs of an "mpshaft" network, 1:1: it locks them while the driver side is not behind the driven side in its driving sense, carries nothing while the driven side is ahead, catches when the driver comes up, engaged with its sides apart it catches at once, carrying 0.8 of `MpOverrunCapNm` held under the least rating on its path (`IMpEnergyLink.CatchTorque`) and in a step no more than brings its sides together, and slips at 0.8 of `MpOverrunCapNm` past the cap; thrown, it carries nothing; `Overrunning` reads true while it is overrunning, `AgainstSense` while it overruns because its driver side turns against its sense; with `TakesLine` the run takes its driver side and sense from the line while the driven side stands, or at once from the one powered side until `Carried`. | [Block-Networks](Block-Networks) |
| `BEBehaviorMpBelt` | A belt between two pulleys of an "mpshaft" network, within one cell or strung with `Connect` to a key in another cell and taken off with `Disconnect`: it carries up to its cap, slips at `MpBeltSlipFraction` of it, and wears by the energy it slips at: a day of slip at its slip torque and the rated speed `MpBeltRatedRadS` wears it out. | [Block-Networks](Block-Networks) |
| `BeltPath` | The geometry of an open belt between two pulleys: its two runs, the cells it claims (those its runs cross and those inside its loop), and `Check`, which answers the refusal code of a belt that cannot be strung there (`exlib-belt-notparallel`, `-plane`, `-reach`, `-overlap`, `-blocked`, `-crossbelt`, in that order). | [Block-Networks](Block-Networks) |
| `BeltAnchor` | A pulley of a belt drawn inside one block's shape: a point on its axis in shape voxels and its rim radius, the two `BeltMesh.Build` takes to lay a strap between pulleys of a megablock that `BeltRenderer` draws turning with its shaft. | [Block-Networks](Block-Networks) |
| `ChainMesh` | The mesh of a chain of whole links over a length, one mesh a block of it, the pitch refitted and no link scaled. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ChainRenderer` | Draws a `ChainMesh` between two moving points, turned from the foot to the head, each mesh in its own cell's light. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `BeltPulley` | A pulley as a belt sees it: the cell holding its axis, the axis it turns about and its size. | [Block-Networks](Block-Networks) |
| `BeltRun` | One straight run of a belt: the line between the two rims' tangent points, in the plane the pulleys turn in. | [Block-Networks](Block-Networks) |
| `BeltStrap` | The belt a click would string, as the projection draws it: the two pulleys, their drawn rim radii, whether it runs crossed and whether the click would refuse it. | [Block-Networks](Block-Networks) |
| `BeltAim` | What a belt in hand with one end held shows: the held end's cell, the `BeltStrap` a click would string and the line for hand assembly's HUD. | [Block-Networks](Block-Networks) |
| `BeltProjection` | Client renderer that draws a `BeltAim`: the strap in the projection's joined or refused colour, the held end's cell marked, and the line on hand assembly's HUD line. | [Block-Networks](Block-Networks) |
| `BeltPaths` | The server's record of every strung belt's cells: owners claim and release them, the cells of a loaded chunk column are claimed again, and a block that meets the strap placed in a claimed cell tells the owner. | [Block-Networks](Block-Networks) |
| `IBeltPathOwner` | A pulley that holds a strung belt: its cell, the two pulleys of the belt, the cells they claim and `PathBlocked`, called when a block is placed in the belt's way. | [Block-Networks](Block-Networks) |
| `MpBeltWear` | The belt law as a part: the cap and slip torque of a belt between pulleys of size 1 and 2, its life of a day of slip at the rated speed, `Advance` by the slip power, `Break` raising `Snapped`, and wear and the broken flag saved through a tree. | [Block-Networks](Block-Networks) |
| `BlockCreativeMpEnergy` | The creative mpenergy source, `exlib:creativempenergy`: a connector on every face that joins the "mpshaft" run of the member beside it; in the creative inventory and in no recipe. | [Block-Networks](Block-Networks) |
| `BlockEntityCreativeMpEnergy` | The drive of the creative mpenergy source: torque falls from `Torque` N*m at rest to nothing at `Speed` rad/s. | [Block-Networks](Block-Networks) |
| `BEBehaviorMpTakeoff` | The one-way link from an "mpshaft" run into a vanilla mechanical-power network: a consumer on the iron shaft and a generator node on the vanilla network. It holds its own axle on the network at the iron speed over `ratio` and 5 rad/s a unit, loads the iron run with the torque it gives, 7,000 N*m a unit over `ratio`, carries at most `ratedNm` at the iron side, and gives no torque and takes no load while a vanilla producer carries the load alone and runs the network faster, or the iron run is stopped. | [Block-Networks](Block-Networks) |
| `BEBehaviorMpBelt` | A belt between two pulleys of an "mpshaft" network: it carries up to its cap, slips at `MpBeltSlipFraction` of it, and wears by the energy it slips at: a day of slip at its slip torque and the rated speed `MpBeltRatedRadS` wears it out. | [Block-Networks](Block-Networks) |
| `BEBehaviorTurningParts` | Turns parts of a block's shape on the angle of the "mpshaft" run that holds its nodes, so every cell of a run shows one angle: the named elements are drawn by the client's motion renderer, the rest goes to the chunk mesh, and `AngleRad` gives a clip the same angle. | [Block-Networks](Block-Networks) |
| `MpLineSound` | The sound of a whole line of shafts: clip, volume, range and the shaft speed it plays at as recorded. Given to each cell through `BEBehaviorTurningParts.SoundAsLine`. | [Block-Networks](Block-Networks) |
| `TurningPart` | One set of shape elements that only turn, with the slot of the node that turns it, its ratio and sign against that node, its axis and pivot in shape space and an optional `Frame` standing in place of the block's shape rotation. |
| `IMpEnergyMeanLoad` | A consumer whose load pulses within a cycle, such as cams or a stroke: it gives the load averaged over a whole cycle, which the run reads to find the speed it is settling to. | [Block-Networks](Block-Networks) |
| `IMpEnergySense` | Implemented on a block entity or behaviour of a junction: `SenseAt(slot, face)` is +1 or -1 for the way a shaft joined across that face is drawn turning against the junction's own parts. Drawing only. | [Block-Networks](Block-Networks) | [Block-Networks](Block-Networks) |
| `MpRunAnglePacket` | The wire form of the `exlibMpTurn` channel that carries each run's angle and speed to clients; not for mod code. | [Block-Networks](Block-Networks) |
| `IMpEnergyMeshes` | A segment whose geared faces are rated and worn apart from the rest of the cell: each mesh face keeps its own strain (`MeshStrain`, `SetMeshStrain`) and strips instead of parting the cell, at once at its `MeshUltimateNm`. | [Block-Networks](Block-Networks) |
| `IMpEnergyProducer` | A node that drives a mechanical-energy run, such as an engine generator or the flywheel's bridge to the vanilla MP network. | [Block-Networks](Block-Networks) |
| `IMpEnergyRim` | A flywheel whose rim strains when the run turns it past its rim limit. | [Block-Networks](Block-Networks) |
| `IMpEnergySegment` | A shaft or bevel cell of a rigid run, with the numbers the torque path rates it by, a rating that may differ across each face. | [Block-Networks](Block-Networks) |
| `IMpEnergyStorage` | A node that stores energy: a flywheel, or the small inherent inertia of a cast-iron shaft or gear. | [Block-Networks](Block-Networks) |
| `MPAnim` | Phase-lock math for mega-block parts (a rotor, a gear, a piston) that must turn in step with a mechanical-power axle rather than merely at a proportional speed. | [Block-Networks](Block-Networks) |
| `MpCamLoad` | A load of evenly spaced cam lifts: each lift costs a fixed energy over its arc, so `StepTorque` averaged over the angle a step turns pays exactly the lifts it passes at any step length, and `DropsCrossed` counts the lift ends a phase advance passes. | [Block-Networks](Block-Networks) |
| `MpEnergyNetwork` | Concrete BlockNetwork for the mechanical-energy system: one shared reservoir that IMpEnergyProducer engines drive, IMpEnergyStorage flywheels buffer, and IMpEnergyConsumer machines load. | [Block-Networks](Block-Networks) |
| `MpEnergyNetworkState` | Live state of one mechanical-energy run modelled as a single spinning shaft: a drive applies torque, machines and friction resist it, and the net torque spins a lumped inertia up or down; stored energy is half the inertia times the squared speed. | [Block-Networks](Block-Networks) |
| `MpDriveShare` | How the drives of an "mpshaft" run share its load, read at one node in N*m at its own speed: the node's part, the load on all the drives that push its way and the most they give together, with the count of the other drives and of those against it; `None` for a node on no run. | [Block-Networks](Block-Networks) |
| `MpRun` | Reads an "mpshaft" run from a machine's own node with no setup: `Read` by network system and node key, `ReadRun` on a `BlockEntityNetworkNode` or a `BEBehaviorNetworkMember`, `ReadDrives` in the same two ways for how its drives share the load, `DemandNm` for the load a link slipping over its cap was asked to carry, `TryRestoreAngle` to put a run that has not turned back at a saved angle; `SaveRun` and `TryRestoreRun` carry a flywheel's run through a save. | [Block-Networks](Block-Networks) |
| `MpRunReading` | What a machine on an "mpshaft" run reads of the run at its node: signed speed in rad/s, the drawn speed of its turning parts, the speed the run is settling to and the torque in N*m the rest of the run can still deliver; `None` for a node on no run. | [Block-Networks](Block-Networks) |
| `MpSegmentReading` | What the torque path last measured at one shaft segment, as a block entity shows it: the torque is the peak over the last second. | [Block-Networks](Block-Networks) |
| `MpShaftSize` | The size class of a shaft segment, which decides what it may join and what it rates. | [Block-Networks](Block-Networks) |

### `ExpandedLib.Industry.Metals`

The metal and alloy catalogue the molten system reads instead of parsing item codes, and the emitter that generates a whole item family for a metal that opts in.

| Type | What it is for | Page |
| --- | --- | --- |
| `MetalAlloyIngredient` | One ingredient of a MetalAlloySpec: a metal short code and its ratio band. | [Extending-Processes](Extending-Processes) |
| `MetalAlloySpec` | Inline alloy ratios for a MetalDef (the vanilla `AlloyRecipe` shape). | [Extending-Processes](Extending-Processes) |
| `MetalCatalogueLoader` | Populates MetalRegistry at `AssetsFinalize` in two passes: a derived baseline of one convention entry per metal in every loaded `worldproperties/block/metal` (vanilla and mods), so a metal shipping no MetalDef still has an entry, then an overlay of every domain's `config/metals/*.json` MetalDef, which enriches or replaces that entry; the overlay's owner is the mod whose domain the file came from, and replacing a baseline metal (owned by `exlib`) or another mod's entry logs a Warning, while the same mod replacing its own is silent. | [Extending-Processes](Extending-Processes) |
| `MetalDef` | One metal or alloy descriptor - the source of truth the molten system reads instead of string-munging item codes. | [Extending-Processes](Extending-Processes) |
| `MetalFamilyEmitter` | Generates the resource item family (ingot / plate / bits / rod / nails) for every MetalDef that opts in via GenerateItemFamily, plus that metal's tools from MetalToolEmitter. | [Extending-Processes](Extending-Processes) |
| `MetalRegistry` | Process-wide catalogue of MetalDefs, consulted by the molten system in place of item-code string surgery. | [Extending-Processes](Extending-Processes) |
| `MetalToolSpec` | Tool stats for a generated metal family (Tools). | [Extending-Processes](Extending-Processes) |

### `ExpandedLib.Industry.Heat`

One process heat balance, captured as the tick computed it, and the block-info readout a furnace or converter shows from it.
A furnace hearth's liquid and a chimney's draught stand beside it.
A shaft column's charge stands there too.
So do a hot body's temperature and a banked hearth's fall.

| Type | What it is for | Page |
| --- | --- | --- |
| `BankCurve` | A banked or out hearth's fall by the calendar toward ambient, with its saved anchor. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `BurdenMix` | The relative parts of ore, flux and fuel in a charge band or a burden stack. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ChargeBandRun` | A stripe of one material and mix that a charge block draws. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `AirPort` | A machine's draw on the air mains under its intake cells: its share by pressure, each blower stroke read once. | [Block-Networks](Block-Networks#air-mains) |
| `AirTaken` | What an `AirPort` took in a tick: litres, cells fed and the air's temperature. | [Block-Networks](Block-Networks#air-mains) |
| `ChargeColumn` | The charge in one shaft column: bands pushed at the top, drawn from the bottom and warmed by the rising gas. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ChargeShaft` | The columns of one shaft: which takes a load, the charging rounds and their save. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ChargeSegment` | One band of a charge column: item code, units, temperature, mix, charging round and ore. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `BEBehaviorFuelBed` | A block entity behavior: one cell of a single fuel, drawn in layers and burned down. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `BEBehaviorSecondFuelBed` | A second fuel bed on a block entity that already has one, saved under its own keys. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `Fire` | The lit flag of one machine, shown on every source it burns. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `FuelBedData` | An item's `fuelbed` attribute: the fuel it stands for, its mass and its bed texture. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `FuelBeds` | The fuel beds of one furnace burnt as one source. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `FuelBedRegistry` | The `FuelBedData` of every item and block that carries a `fuelbed` attribute. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `FuelKind` | The fuel an item stands for in a fuel bed. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `IFurnaceHeat` | Something that heats a furnace: fuel beds, a burner, an element. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `HeatAsk` | What a furnace asks of a heat source over a tick, in hours of full fire and in kilograms of fuel. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `HeatBalance` | One evaluation of a process heat balance, captured as the tick computed it so block info reads the contributors without recomputing. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `HeatBalanceHud` | Formats the shared part of a furnace or converter heat-balance readout: internal temperature, the threshold it must clear, the heat-in and heat-loss ledger, and the blast state. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `HeatBalanceLedgerKeys` | The lang keys a HeatBalance ledger reads, supplied by the machine because exlib ships no lang of its own. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `HeatBody` | The temperature of a hot body and of the air around it, and the laws that move it. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `HearthPool` | The liquid in a furnace hearth: one layered column of iron and slag over the pool cells, saved as four arrays. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `PoolBandRun` | A stripe of a hearth pool that a window draws as one slab. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `PoolLayer` | What a stripe of a pool window draws. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `PoolMaterial` | Iron or slag, the material of a pool layer. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `PoolSegment` | One layer of a hearth pool: material, units, temperature and whether it has set. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SoakBed` | The heats of pieces soaking in a chamber, one per place, and the up-only soak law. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `StackBore` | A chimney several flues join: its height, its side and the side of the flues. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `StackDraught` | What a chimney pulls: the head of the hot column, the fuel it draws air for, the air factor, and the gas several flues mix in one bore. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `StackDraughtRates` | The four rates `StackDraught` reckons by, filled by the caller from its own config. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `StackInlet` | One way gas or air enters a flue: its heat or its kW, its resistance, its lengths of flue, a most and a fixed flow. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `StackRun` | One flue at a chimney: how many inlets it has and its turn into the bore. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `TapPort` | One tap-hole: its plug, the pour into the sink under the spout or onto the floor, and the stream. | [Helpers-and-Renderers](Helpers-and-Renderers) |

### `ExpandedLib.Industry.Helpers`

Content helpers shared across the family mods: display names that carry a block's material variant, tool-mold drops, particles and sounds.

| Type | What it is for | Page |
| --- | --- | --- |
| `ExBlockNames` | Composes block display names that include the block's material variant: pipe metal ("Piping (Straight, Steel)"), canal rock, passthrough brick and refractory tier, so that same-shaped blocks of different materials are distinguishable in the inventory, handbook and look-at HUD. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExMoldDrops` | Reads a tool mold's cast-product templates off its block attributes: the vanilla `drop` (single) or `drops` (array) schema, resolved with the mold's own domain as the default for unqualified codes, matching `BlockEntityToolMold.GetMoldedStacks`. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExMoldGate` | Cross-mod hook for asking whether a tool-mold type is currently disabled by a config gate, without the asker referencing the mod that owns the molds. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExParticles` | Shared catalogue of particle effects for the mod family. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExSoundLoop` | One machine's looping sound: loaded once on the client, started and stopped with the machine (`Update`) or driven by a turning thing's speed (`Follow`), scaled by the player's machine-sound volume, released for good by `Dispose` from `OnBlockRemoved` and `OnBlockUnloaded`. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `ExSounds` | Shared catalogue of sound asset locations and play helpers used across the mod family. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `GlowHold` | Holds a falling block-light step of a block entity for a tenth of a game hour, so a light that falls and rises again relights once; saved in the entity's tree. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `GlowRelight` | The relight of the cells that show a block light when its level changes. | [Helpers-and-Renderers](Helpers-and-Renderers) |
| `SoundRank` | The place of a power train loop among the eight one player hears at once: line, belt, flywheel, gears, wheel, machine, the lowest silent first. Set as `ExSoundLoop.Rank`. | [Helpers-and-Renderers](Helpers-and-Renderers) |

### `ExpandedLib.Industry.Casting`

The casting station kinds a mold pattern is cast at, the spec a pattern has at each, and the tool-mould fit catalogue.

| Type | What it is for | Page |
| --- | --- | --- |
| `BlockEntitySandStation` | A one-cell sand station: rammed with its kind's sand, a pattern impressed and pressed, filled from a launder or a carried pour through the taps its filling draws, seating the dry cores of a cored pattern, shaken out; it draws its sand, its impression's metal and an optional feed surface. | [Extending-Processes](Extending-Processes) |
| `BlockSandStation` | The block of a sand station of one or many cells: routes a click on any cell to its entity, keeps to its `pit`, and shakes out a set casting and spills liquid metal when broken. | [Extending-Processes](Extending-Processes) |
| `CastingPatterns` | Recognises a mold pattern, an item some casting job names, and at load reports every item and block that carries a `mold` attribute. | [Extending-Processes](Extending-Processes) |
| `CastingStationKind` | One kind of casting station a casting job can press at: the moulds it takes, the sand meshes its cells show, the moulding sand it is rammed with, its name, the blocks that stand as it and the surfaces file its metal is drawn by. | [Extending-Processes](Extending-Processes) |
| `CastingWork` | The `casting` work schema: builds a station from a machine file and the mould of a pattern's job, names two jobs of one station with one pattern, and gives a pattern's specs (`SpecsOf`, or `For` one station). | [Production-Machines](Production-Machines) |
| `FillOrder` | The order the pieces of a filling take metal: chain, pairs or rows. | [Extending-Processes](Extending-Processes) |
| `FirstSand` | The sand a diagram click paid for a station's first stage: records its rock and drops it when the station breaks before the second stage. | [Extending-Processes](Extending-Processes) |
| `MoldFitRegistry` | The merged list of oversize tool-mould types, matched against a mould block's tooltype variant, filled from `config/moldfits` and `Contributors`. | [Extending-Processes](Extending-Processes) |
| `FillingShape` | What a filling's shape says of its metal: the boxes under its top-level group `Metal`. | [Extending-Processes](Extending-Processes) |
| `FillingShapes` | The fillings the loaded world's patterns press, each read once from its shape. | [Extending-Processes](Extending-Processes) |
| `FlaskHelp` | The right-click lines of a sand flask block, one per action the flask takes now with the items that do it. | [Extending-Processes](Extending-Processes) |
| `MoldFeed` | One cut in a filling's sand that metal stands in beside the pieces, from the filling's group `Metal`. | [Extending-Processes](Extending-Processes) |
| `MoldFeedKind` | What a cut in the sand is to the metal running through it: tap, runner, gate, sprue or riser. | [Extending-Processes](Extending-Processes) |
| `MoldFits` | Classifies a tool mould block as small or oversize: the `moldFit` block attribute decides first, else a tooltype in MoldFitRegistry. | [Extending-Processes](Extending-Processes) |
| `MoldFitSet` | The tool-mould types one catalogue file or one C# contribution declares oversize. | [Extending-Processes](Extending-Processes) |
| `MoldSpec` | The spec a mold pattern has at one station, built from its casting job; `Takes` says whether a metal casts the piece. | [Extending-Processes](Extending-Processes) |
| `MouldKind` | How a station's pattern is moulded: open, or closed under a cope. | [Extending-Processes](Extending-Processes) |
| `PitCheck` | Whether a station's footprint stands in a dug pit: solid ground under every cell, and beside it a solid block, a molten canal at a launder face or one closed toward it. | [Extending-Processes](Extending-Processes) |
| `SandStationAction` | What a click on a sand station resolves to: ram, imprint, press, harvest or a refusal. | [Extending-Processes](Extending-Processes) |
| `SandStationLevel` | How much moulding sand a station holds: empty, half or full. | [Extending-Processes](Extending-Processes) |
| `SandStationLogic` | A sand station's pure rules: click precedence, press, fill order and yield, misrun, intake and the sand shape drawn. | [Extending-Processes](Extending-Processes) |
| `SandStationPressOutcome` | What pressing a pattern into an existing impression comes to: bed, full or another pattern. | [Extending-Processes](Extending-Processes) |
| `SandStationYield` | What a shake-out gives: whole parts and units of scrap. | [Extending-Processes](Extending-Processes) |

### `ExpandedLib.Industry.Forming`

The stock forms a rolling mill takes and the feedstock its deck admits.

| Type | What it is for | Page |
| --- | --- | --- |
| `FeedstockEntry` | A mill deck admission: the item code a player offers and the stock item it enters as. | [Extending-Processes](Extending-Processes) |
| `RollingWork` | The `rolling` work schema of the mill's derived jobs: one stock piece in, one product out after a count of passes. | [Extending-Processes](Extending-Processes) |
| `RollSetItem` | A roll set the world holds: its collectible and its spec. | [Extending-Processes](Extending-Processes) |
| `RollSets` | Lists the roll sets a world holds. | [Extending-Processes](Extending-Processes) |
| `RollSetSpec` | The `rollset` attribute of a collectible: its family, the stock forms it takes, its barrel and torque. | [Extending-Processes](Extending-Processes) |
| `StockForm` | Dimensions of a piece of rolling stock as it enters the mill, and how it spreads as the rolls flatten it. | [Extending-Processes](Extending-Processes) |
| `StockFormRegistry` | The merged catalogue of stock forms and mill feedstock, filled from `config/stockforms` and `Contributors`; the first declaration stands. | [Extending-Processes](Extending-Processes) |
| `StockFormSet` | The stock forms and feedstock one catalogue file or one C# contribution declares. | [Extending-Processes](Extending-Processes) |

### `ExpandedLib.Industry.Benches`

The cut of a bench stroke on the crank.

| Type | What it is for | Page |
| --- | --- | --- |
| `StrokeCut` | The cut of a bench stroke on the crank: how much of the input shaft's turn a blade or die spends in the stock, and the torque that costs. | [Extending-Processes](Extending-Processes) |
| `StrokeJob` | A job of the `strokes` schema as a bench reads it: input, output, counts, gauge, branch, strokes and cut. | [Production-Machines](Production-Machines) |
| `StrokeJobs` | Which job a stroke bench does on a piece, given the tool it holds, the gauge and the branch. | [Production-Machines](Production-Machines) |
| `StrokesWork` | The `strokes` work schema: checks a bench job's work block and names the jobs that claim the same piece. | [Production-Machines](Production-Machines) |

### `ExpandedLib.Industry.Machining`

The tooling a machine is fitted with: dies, cutting tools and their wear.

| Type | What it is for | Page |
| --- | --- | --- |
| `MachineTool` | The cutting tooling a machine is fitted with: a consumable carrying a hardness tier and, optionally, its tool kind and the item it leaves when worn out. | [Extending-Processes](Extending-Processes) |
| `MachineToolSpec` | A machine tool as its `machinetool` attribute declares it: tier, tool kind and spent drop. | [Extending-Processes](Extending-Processes) |
| `MachineToolWear` | The one wear rule of fitted tooling (machine cutters, drill bits, dies and patterns), and the drop a worn-out tool leaves. | [Extending-Processes](Extending-Processes) |

### `ExpandedLib.Industry.Materials`

The canonical role tokens the machines classify flux, fuel, ore, scrap and charge by.

| Type | What it is for | Page |
| --- | --- | --- |
| `Roles` | The canonical material-role tokens the machines classify by. | [Extending-Processes](Extending-Processes) |

## Obsolete members

A member on its way out is listed here, marked `[Obsolete]` in the code with its replacement named, for the one full release it stays deprecated before it is removed. If you call something in this table, the replacement column is the whole migration.

| Member | Replacement | Obsolete since | Removed in |
| --- | --- | --- | --- |
| `ExlibValues.LitresPerPipe`, `GasLeakRate`, `LiquidLeakRate`, `EvaporationLitresPerDay` | the same names on `IndustryValues` | 0.9.0 | kept while ppex 0.7.1 and smex 0.10.1 load |
| `MaxAwayCatchupSteps`, `AwayCatchupStepSeconds` on `BlockEntityProductionMachine`, `BlockEntityMultiblockMachine` and `BEBehaviorProductionMachine` | none - nothing reads it; the fast-forward replays the time a machine was unloaded | 0.9.0 | not before 0.10.0 |
| `GameTime.SecondsBetween(double, double)` | none - it returns 0 | 0.9.0 | not before 0.10.0 |
