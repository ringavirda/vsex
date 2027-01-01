using System.Collections.Generic;
using ExpandedLib.Config;
using ExpandedLib.Industry.Heat;
using Vintagestory.API.Common;

namespace IronIndustryExpanded;

/// <summary>JSON-serializable gameplay tunables for Iron Industry Expanded, loaded from the
/// <c>iiex</c> section of <c>ModConfig/ex_values.json</c>. Accessed through <see cref="IiexValues"/>.</summary>
[ExConfigRegister(
  "ex_values.json",
  "iiex",
  Manageable = true,
  ResetUnrecorded = true
)]
public class IiexConfig : IExVersionedConfig {
  /// <summary>Mod version that last wrote this file; drives the <see cref="Migrations"/> resets.
  /// Managed by <see cref="ExConfigRegister{TConfig}"/> - do not set by hand.</summary>
  public string? ConfigVersion { get; set; }

  /// <summary>Version-driven default resets; add one entry per release that rebalances values
  /// existing configs must pick up.</summary>
  public static readonly ExConfigMigration[] Migrations = [];

  #region Molten system
  /// <summary>Temperature cooldown speed ( deg C per game hour) applied to the cast molds and the bessemer charge.
  /// Canal cells, ladles and sand cool by their charge's surface over volume (<c>MoltenCooling</c>); a tool mold
  /// under a tap cools at <c>MoltenMetal.VanillaMoldCooldownSpeed</c>.</summary>
  public float MoltenCooldownSpeed { get; set; } = 24f;

  /// <summary>Units a shank ladle holds.</summary>
  public int ShankLadleMaxUnits { get; set; } = 600;

  /// <summary>Units per second a carried shank ladle pours.</summary>
  public int ShankLadlePourRate { get; set; } = 50;

  /// <summary>Units the static ladle's bath holds: the 16-sided vessel's drawn bath to its metal line at 2.5 units
  /// a cubic sixteenth, about five converter heats.</summary>
  public int LadleCapacity { get; set; } = 28400;

  /// <summary>Multiplier on the cooldown speed of a ladle bath, shank or static, while a charcoal or coke cover lies
  /// on it (Kirk, The Cupola Furnace, p. 152); the cover goes when the bath is poured out.</summary>
  public float LadleCoverCooldownFactor { get; set; } = 0.5f;

  /// <summary>Pieces of charcoal or coke a shank ladle's cover takes: the drawn bed and lumps, about 20 cubic voxels,
  /// against the 256 a piece spreads in vanilla's pile layer (2 pieces over 16 x 16 voxels, 2 voxels high).</summary>
  public int ShankLadleCoverItems { get; set; } = 1;

  /// <summary>Pieces of charcoal or coke the static ladle's cover takes: the drawn bed and lumps, about 390 cubic
  /// voxels, against the 256 a piece spreads in vanilla's pile layer.</summary>
  public int LadleCoverItems { get; set; } = 2;

  /// <summary>Units per second the static ladle pours into the canal start under its nozzle while its stopper is open;
  /// the converter's pour rate, so the ladle is never the bottleneck.</summary>
  public int LadlePourRate { get; set; } = 44;

  /// <summary>Multiplier on vanilla's tool-mold cooldown speed (<c>MoltenMetal.VanillaMoldCooldownSpeed</c>)
  /// for metal cast in a mold parked under a canal tap; the cast keeps the rate when the mold is
  /// lifted off. Below 1 the cast holds heat longer, 1 cools as a mold poured by hand.</summary>
  public float TapMoldCooldownCoefficient { get; set; } = 1f;

  /// <summary>Ambient temperature ( deg C) the molten system cools toward.</summary>
  public float MoltenAmbientTemperature { get; set; } = 20f;

  /// <summary>Fraction (0..1) of a poured metal's temperature the cast-iron mold body soaks up as
  /// its own heat-sink glow.</summary>
  public float CastMoldHeatSinkFraction { get; set; } = 0.7f;

  /// <summary>How fast ( deg C per game hour) a cast-iron mold body sheds its heat-sink glow toward ambient.</summary>
  public float CastMoldBodyCooldownPerHour { get; set; } = 3000f;

  /// <summary>Pour temperature ( deg C) above which a small fired-clay tool mold refuses the pour
  /// of a crucible or a ladle; cast-iron molds and the large anvil/helve-hammer molds are exempt.
  /// The default is the hottest a vanilla firepit heats a crucible (coke burns at 1340), so clay holds
  /// any pour a vanilla crucible and fuel can make.</summary>
  public float ClayMoldHeatCeiling { get; set; } = 1340f;

  /// <summary>Whether the enhanced mold handling (spill/burn/carry) also applies to vanilla clay
  /// tool molds; toggle live with <c>/exmod config iiex EnhanceVanillaMolds true|false</c>.</summary>
  public bool EnhanceVanillaMolds { get; set; } = false;

  /// <summary>Minimum mold-content temperature ( deg C) that burns a bare-handed player carrying a
  /// filled mold; always applies to cast molds, and to vanilla clay molds when
  /// <see cref="EnhanceVanillaMolds"/> is on.</summary>
  public float MoldBurnMinTemperature { get; set; } = 200f;

  /// <summary>Item code recovered when a molten metal's solid drop cannot be resolved and it
  /// declares no <c>RecoveryFallback</c> of its own.</summary>
  public string MetalRecoveryFallback { get; set; } = "iiex:slag";

  // The per-connection flow driver lives in exlib's config; these cooldown values are iiex's own.

  /// <summary>Metal capacity (units) of a plain canal cell; the start cell holds twice this, a tap half.</summary>
  [ExConfigRange(1)]
  public int CanalDefaultUnitCapacity { get; set; } = 110;

  /// <summary>Default canal-tap network drain speed (units/s) when no <c>drainSpeed</c> attribute is set.</summary>
  public float CanalDefaultDrainSpeed { get; set; } = 20f;

  /// <summary>Default large-mold capacity (units) when the mold sets no <c>requiredUnits</c> attribute.</summary>
  public int MoldDefaultUnits { get; set; } = 100;

  /// <summary>Fire-clay consumed to stop a furnace tap with a clay plug.</summary>
  public int TapPlugClayCost { get; set; } = 4;

  /// <summary>Fire-clay a player gets back for breaking a plug out with the rabble; a plug the iron forces out
  /// returns none, and so does creative mode.</summary>
  public int TapUnplugClayRefund { get; set; } = 0;
  #endregion

  // Ignition has no charge threshold: it is positional and pneumatic, not a quantity of charge.

  #region Air blower / blast
  // The furnace's blast is settled at its operating point p = K Q^2, no threshold; see BlastOperatingPoint.

  /// <summary>Blast resistance (kPa per (m3/s)^2 of free air) of a furnace whose raceway burns charcoal, both
  /// tuyeres fed: the gauge reads <c>K Q^2</c>.</summary>
  public float BfBlastDemandKCharcoal { get; set; } = 10.3f;

  /// <summary>Blast resistance (kPa per (m3/s)^2 of free air) of a furnace whose raceway burns coke, both
  /// tuyeres fed.</summary>
  public float BfBlastDemandKCoke { get; set; } = 26.9f;

  /// <summary>Free air (L/s) at which a charcoal raceway runs at its full heat; less air cools it. The reading's
  /// divisor only, it demands nothing.</summary>
  public float BfBlastNeedCharcoal { get; set; } = 472f;

  /// <summary>Free air (L/s) at which a coke raceway runs at its full heat; less air cools it.</summary>
  public float BfBlastNeedCoke { get; set; } = 620f;
  #endregion

  #region Pipes
  // iiex owns the riveted and cast pipe tiers; siex owns rolled. Generic pipe-network constants
  // live in exlib's config.

  /// <summary>Gauge atm (above ambient) a plain riveted pipe segment bursts above; the pipe tier registers
  /// <c>1 + this</c> absolute, which sets network capacity as <c>burst x pipes x litresPerPipe</c>.</summary>
  public float RivetedPipeBurstPressure { get; set; } = 2.5f;

  /// <summary>Throughput (L/s) of a riveted pipe segment; the weakest segment caps the whole run.
  /// Derived from tier only, never from bore. Air reads <see cref="RivetedPipeAirThroughput"/> instead.</summary>
  public float RivetedPipeThroughput { get; set; } = 50f;

  /// <summary>Throughput (L/s) of a riveted pipe segment carrying air; the default is the air a 10 in blast main passes.</summary>
  public float RivetedPipeAirThroughput { get; set; } = 944f;

  /// <summary>Gauge atm (above ambient) a plain cast pipe segment bursts above; the weakest pipe limits a run.</summary>
  public float CastPipeBurstPressure { get; set; } = 4.5f;

  /// <summary>Throughput (L/s) of a plain cast pipe segment; rated by throughput, not bore. Air reads
  /// <see cref="CastPipeAirThroughput"/> instead.</summary>
  public float CastPipeThroughput { get; set; } = 120f;

  /// <summary>Throughput (L/s) of a plain cast pipe segment carrying air; the default is the air a 10 in blast
  /// main passes.</summary>
  public float CastPipeAirThroughput { get; set; } = 944f;

  /// <summary>Whether a newly placed iiex pipe segment joins the physical pipeflow network instead of the lumped pipe network; a placed segment keeps the network it joined.</summary>
  public bool FlowPipes { get; set; } = false;

  /// <summary>Gas (L/s) a vanilla chimney draws from the network when capping the top connector
  /// of a chimney-ventable fitting (a passthrough / passthrough-bend).</summary>
  public float ChimneyGasDrawRate { get; set; } = 16.0f;

  /// <summary>Temperature ( deg C) at which water boils into steam / steam condenses into water.</summary>
  public float BoilingPoint { get; set; } = 100f;
  #endregion

  #region Blast furnace - heat balance
  // T_process = T_in - T_loss, floored at ambient.

  /// <summary>Temperature ( deg C) a lit charge holds on its own, before any coke credit or draught.</summary>
  public float BfCombustionBaseTemp { get; set; } = 950f;

  /// <summary>Temperature ( deg C) coke combustion adds at the reference coke ratio with full blast supply.</summary>
  public float BfCombustionCokeGain { get; set; } = 900f;

  /// <summary>Slice carbon fraction a coke raceway's combustion gain is calibrated at: its working round of 5.32 burden items a coke item. Game-only; blended with <see cref="BfReferenceFuelFracCharcoal"/> by the raceway's carbon share.</summary>
  public float BfReferenceFuelFracCoke { get; set; } = 0.0573f;

  /// <summary>Slice carbon fraction a charcoal raceway's combustion gain is calibrated at: its working round of 3.44 burden items a charcoal item. Game-only.</summary>
  public float BfReferenceFuelFracCharcoal { get; set; } = 0.0261f;

  /// <summary>How strongly the combustion gain responds to a coke ratio off the reference fraction.</summary>
  public float BfCokeSensitivity { get; set; } = 0.35f;

  /// <summary>Floor on the coke factor.</summary>
  public float BfMinFuelFactor { get; set; } = 0.35f;

  /// <summary>Ceiling on the coke factor.</summary>
  public float BfMaxFuelFactor { get; set; } = 1.25f;

  /// <summary>Coke fraction assumed for charge carrying no burden mix (legacy count-only blast
  /// mix), and the ore share's complement for unstamped charge. The reference of every furnace but the blast furnace's shaft.</summary>
  public float BfDefaultFuelFrac { get; set; } = 0.20f;

  /// <summary>Flux fraction assumed for charge carrying no burden mix. Keep at or above every
  /// grade's flux floor.</summary>
  public float BfDefaultFluxFrac { get; set; } = 0.05f;

  /// <summary>Hearth heat ( deg C) a blast furnace loses to a melting zone with no flux; one off the
  /// <c>standard</c> band of <see cref="BurdenProfiles"/> by less pays by the square.</summary>
  [ExConfigRange(0, 10_000)]
  public float BfFluxHeatCost { get; set; } = 300f;

  /// <summary>Share of its iron a load with no flux loses to the slag in a blast furnace; one under the
  /// <c>standard</c> band by less loses by the square.</summary>
  [ExConfigRange(0, 1)]
  public float BfFluxIronLost { get; set; } = 0.30f;

  /// <summary>Ore items' slag one limestone item over the <c>standard</c> band makes.</summary>
  [ExConfigRange(0, 100)]
  public float BfSlagPerExcessFlux { get; set; } = 3f;

  /// <summary>Air factor with no pressurised blast at all - the draught of a furnace with no stack
  /// (shafts, cupola, retort, coke oven).</summary>
  [ExConfigRange(0, 1)]
  public float BfNaturalDraughtFactor { get; set; } = 0.5f;

  /// <summary>Share of its draught a stack keeps with the damper shut.</summary>
  public float StackDamperShutFactor { get; set; } = 0.35f;

  /// <summary>Share of its draught a stack keeps while a charge door stands open and spills the
  /// pull into the room.</summary>
  public float StackVentingFactor { get; set; } = 0.6f;

  /// <summary>Density of air at the flue gas's heat over the flue gas's density: Rankine's 24/25, the
  /// gas being heavier than air at the same heat. Equation 8, 24 lb of air to the pound of fuel.</summary>
  [ExConfigRange(0.5, 1)]
  public float StackGasDensityRatio { get; set; } = 0.96f;

  /// <summary>Cubic metres of air at 0 C a kilogram of fuel burns in a stack-fired furnace. Rankine
  /// p. 286, 300 cu ft a pound.</summary>
  [ExConfigRange(5, 50)]
  public float ChimneyAirPerFuelKg { get; set; } = 18.73f;

  /// <summary>Resistance, in velocity heads, of a grate and its fuel bed to the draught. Peclet in
  /// Rankine p. 287, coal grates of 20-24 lb a sq ft an hour.</summary>
  [ExConfigRange(0, 200)]
  public float GrateResistance { get; set; } = 12f;

  /// <summary>Friction coefficient of a sooty flue. Peclet in Rankine p. 287.</summary>
  [ExConfigRange(0.001, 0.1)]
  public float FlueFriction { get; set; } = 0.012f;

  /// <summary>Air factor of a stack drawing at least its furnace's need. Game-only.</summary>
  [ExConfigRange(0.1, 1)]
  public float FireboxTopAirFactor { get; set; } = 0.74738f;

  /// <summary>Flue section, in m2, of the puddling furnace's stack. Truran's 24 in square. Game-only.</summary>
  [ExConfigRange(0.05, 4)]
  public float PuddlingFlueAreaM2 { get; set; } = 0.372f;

  /// <summary>Kilograms of fuel a game hour the puddling furnace needs to reach its process heat.
  /// Bauerman pp. 267-268, 1 1/2-2 cwt an hour at the middle.</summary>
  [ExConfigRange(1, 1000)]
  public float PuddlingFiringKgPerHour { get; set; } = 89f;

  /// <summary>Flue section, in m2, of the heating furnace's stack. The puddling furnace's, Truran
  /// p. 226. Game-only.</summary>
  [ExConfigRange(0.05, 4)]
  public float HeatingFlueAreaM2 { get; set; } = 0.372f;

  /// <summary>Kilograms of fuel a game hour the heating furnace needs to reach its process heat.
  /// Truran's 12 sq ft fireplace at Bauerman's puddling rate a sq ft.</summary>
  [ExConfigRange(1, 1000)]
  public float HeatingFiringKgPerHour { get; set; } = 142f;

  /// <summary>Flue section, in m2, of the crucible furnace's stack. The drawn 1 m bore. Game-only.</summary>
  [ExConfigRange(0.05, 4)]
  public float CrucibleFlueAreaM2 { get; set; } = 1f;

  /// <summary>Kilograms of fuel a game hour the crucible furnace needs to reach its process heat.
  /// Rankine's 24 lb a sq ft an hour on the hearth's 1 m2 of holes.</summary>
  [ExConfigRange(1, 1000)]
  public float CrucibleFiringKgPerHour { get; set; } = 118f;

  /// <summary>Resistance, in velocity heads, of the crucible's deep fuel bed to the draught. Percy's
  /// pots stand in a deep bed of coke. Game-only.</summary>
  [ExConfigRange(0, 200)]
  public float CrucibleBedResistance { get; set; } = 60f;

  /// <summary>Mass in kg of one charcoal item in a firebox bed: 1.92 times the 1/16 m3 item's mass.
  /// Game-only.</summary>
  [ExConfigRange(1, 1000)]
  public float FuelItemMassCharcoalKg { get; set; } = 19.2f;

  /// <summary>Mass in kg of one coke item in a firebox bed: 1.92 times the 1/16 m3 item's mass.
  /// Game-only.</summary>
  [ExConfigRange(1, 1000)]
  public float FuelItemMassCokeKg { get; set; } = 53.9f;

  /// <summary>Mass in kg of one bituminous coal or anthracite item in a firebox bed: 1.92 times the
  /// 1/16 m3 item's mass. Game-only.</summary>
  [ExConfigRange(1, 1000)]
  public float FuelItemMassCoalKg { get; set; } = 95.9f;

  /// <summary>Blast-supply fraction (arrived air / demanded air) below which a lit furnace counts
  /// as air-starved. 0 disables air-starvation extinguish.</summary>
  public float BfStarvationSupplyFrac { get; set; } = 0.1f;

  /// <summary>Degrees of <c>T_in</c> gained per degree the blast is preheated above ambient.</summary>
  public float BfPreheatCoefficient { get; set; } = 0.35f;

  /// <summary>Baseline heat loss ( deg C) radiated through the stack. A blown blast furnace pays it divided by the share of its need the air burns.</summary>
  public float BfRadiationLossBase { get; set; } = 120f;

  /// <summary>Heat loss ( deg C) from cold charge mass with the furnace loaded to its capacity
  /// (<c>BlockEntityFurnaceCore.ChargeCapacityUnits</c>); linear in load on the firebox branches, least at a full shaft and
  /// growing as its stock falls (<see cref="BfLetDownLossShare"/>).</summary>
  public float BfChargeLossFull { get; set; } = 310f;

  /// <summary>Share of <see cref="BfChargeLossFull"/> a blast furnace pays on top of it when let down to an empty stock; none at a full one.</summary>
  public float BfLetDownLossShare { get; set; } = 0.1f;

  /// <summary>Heat loss ( deg C) the hearth takes while the shaft's tunnel-head charging door, above the stock, stands open.</summary>
  public float BfOpenDoorTopLoss { get; set; } = 10f;

  /// <summary>Ambient temperature ( deg C) the loss term is calibrated at; only colder than this costs heat.</summary>
  public float BfAmbientReferenceTemp { get; set; } = 20f;

  /// <summary>Heat loss ( deg C) per degree the ambient sits below <see cref="BfAmbientReferenceTemp"/>.</summary>
  public float BfAmbientLossPerDegree { get; set; } = 1.0f;

  /// <summary>Ambient temperature ( deg C) assumed when the climate is unavailable (unloaded chunk, headless).</summary>
  public float BfAmbientFallbackTemp { get; set; } = 20f;

  /// <summary>How fast ( deg C per game hour) the hearth climbs toward its process temperature.</summary>
  public float FireboxHeatRatePerHour { get; set; } = 480f;

  /// <summary>How fast ( deg C per game hour) the hearth falls back toward its process temperature, and an out firebox furnace toward ambient.</summary>
  public float FireboxCoolRatePerHour { get; set; } = 480f;

  /// <summary>How fast ( deg C per game hour) a shaft furnace's pool (blast furnace, cupola) falls toward a cooler hearth, and a breached one with no blast toward a lower process temperature.</summary>
  [ExConfigRange(1, 10000)]
  public float ShaftCoolRatePerHour { get; set; } = 150f;

  /// <summary>Game hours in which a banked or out shaft furnace's hearth closes 1 - 1/e of the way to its resting temperature, and
  /// a blown blast furnace's under a cooler flame the same way, stopping at the flame.
  /// The wall's heat capacity over its loss to the air is 550 h; the bank runs it 30 times faster, as the blow-in does.</summary>
  [ExConfigRange(1, 10000)]
  public float ShaftBankTauHours { get; set; } = 18.3f;

  /// <summary>Share of its air need that leaks through a banked shaft furnace and burns zone carbon, for heat only: 0.005 of the
  /// need at the physical wall loss. The burn does not scale with the bank's time scale; <see cref="BankLeakLiftC"/> does.</summary>
  [ExConfigRange(0, 1)]
  public float BankLeakFrac { get; set; } = 0.005f;

  /// <summary>Degrees C over ambient at which a banked shaft furnace holds while its zone still has carbon to leak-burn: the
  /// leak's heat over the wall's loss at the bank's time scale.</summary>
  [ExConfigRange(0, 1000)]
  public float BankLeakLiftC { get; set; } = 88f;

  /// <summary>Hearth temperature ( deg C) under which a banked shaft furnace is out once it has had no air for a game
  /// hour: charcoal's glow, where vanilla's incandescence starts and the molten-metal glow starts.</summary>
  [ExConfigRange(0, 1500)]
  public float BankOutTemp { get; set; } = 500f;

  /// <summary>Share of its air need that a breached, lit shaft furnace draws through the hole by its stack's draught and burns
  /// as zone carbon, for heat only: about 0.1 to 0.2 of the need at the stack height.</summary>
  [ExConfigRange(0, 1)]
  public float BreachDraughtFrac { get; set; } = 0.12f;

  /// <summary>Share of <see cref="ShaftBankTauHours"/> that the stockline band's time constant is: bands fall on their own
  /// curves, from the tuyere band at the full constant to the stockline band at this share, linear in height.</summary>
  [ExConfigRange(0.01, 1)]
  public float BankTopTauFrac { get; set; } = 0.25f;

  /// <summary>How fast ( deg C per game hour) an out coke oven falls toward ambient, and a lit one toward a lower process temperature.</summary>
  [ExConfigRange(1, 10000)]
  public float RetortCoolRatePerHour { get; set; } = 120f;

  /// <summary>Game-only. Units of iron the blast furnace makes per m3 of free air blown through a charcoal raceway,
  /// the period ratio to a bloomery's fire (6.18 at the furnace's need) times vanilla's bloomery.</summary>
  public float BfMakePerAirCharcoal { get; set; } = 0.2183f;

  /// <summary>Game-only. Units of iron the blast furnace makes per m3 of free air blown through a coke raceway
  /// (the ratio 6.58).</summary>
  public float BfMakePerAirCoke { get; set; } = 0.1767f;

  /// <summary>Game-only. Charcoal items the blast furnace burns per unit of iron it makes, 0.60 of vanilla's
  /// bloomery.</summary>
  public float BfFuelPerUnitCharcoal { get; set; } = 0.0060f;

  /// <summary>Game-only. Coke items the blast furnace burns per unit of iron it makes, 0.39 of vanilla's
  /// bloomery.</summary>
  public float BfFuelPerUnitCoke { get; set; } = 0.00388f;

  /// <summary>Gas heat capacity (charge units per degree) the raceways make each second at full blast (times the air over the need past it), split over the
  /// columns that hold fuel at the raceway.</summary>
  public float BfRacewayGasPerSecond { get; set; } = 7f;

  /// <summary>Share of the gas's remaining excess temperature one unit of charge absorbs as the
  /// gas passes it; a band of <c>U</c> units takes <c>1 - (1-this)^U</c>.</summary>
  public float BfShaftGasTransferFrac { get; set; } = 0.035f;

  /// <summary>Share of the rising gas's heat above ambient that the fresh charge's drying and preheat take in the shaft's top
  /// band; it leaves with the top gas, so a working stockline stands at a few hundred degrees while the tuyeres stand at flame
  /// heat.</summary>
  public float BfTopHeatSinkFrac { get; set; } = 0.8f;

  /// <summary>The <c>fuel</c>-role value that counts as one unit of carbon, set to coke's.
  /// Per-fuel values live in <c>assets/iiex/config/materialroles.json</c>.</summary>
  public float BfFuelCarbonReference { get; set; } = 2f;

  /// <summary>Iron units the blast furnace recovers per laid ore item in the burden it melts.</summary>
  public float BfIronPerOreUnit { get; set; } = 8.5f;

  /// <summary>Iron units the blast furnace recovers per laid roasted-ore item in the burden it melts.</summary>
  [ExConfigRange(1, 20)]
  public float BfIronPerRoastedOreUnit { get; set; } = 9.2f;

  /// <summary>Laid ore and lime items one burden item is cut from at the bedding floor.</summary>
  [ExConfigRange(1)]
  public int BurdenLaidItemsPerItem { get; set; } = 6;

  /// <summary>Slag units the blast furnace renders per unit of ore content, alongside
  /// <see cref="BfIronPerOreUnit"/>; the default is coke's period ratio of 1.8 iron to 1 slag.</summary>
  public float BfSlagPerOreUnit { get; set; } = 8.5f / 1.8f;

  /// <summary>Slag units per unit of ore content on charcoal; the default is its period ratio of 4.5 iron to 1 slag.
  /// The raceway's fuel blends it with <see cref="BfSlagPerOreUnit"/> by the coke share.</summary>
  public float BfSlagPerOreUnitCharcoal { get; set; } = 8.5f / 4.5f;

  /// <summary>Degrees of margin above the melt point worth one full <see cref="BfMeltMarginGain"/> step.</summary>
  public float BfMeltMarginReference { get; set; } = 200f;

  /// <summary>Melt-speed gained per <see cref="BfMeltMarginReference"/> of margin above the melt point.
  /// Set to 0 for a flat melt rate regardless of how hard the furnace is being blown.</summary>
  public float BfMeltMarginGain { get; set; } = 0.75f;

  /// <summary>Slowest the melt cycle can run, as a multiple of the nominal rate.</summary>
  public float BfMeltSpeedMin { get; set; } = 0.5f;

  /// <summary>Fastest the melt cycle can run, as a multiple of the nominal rate.</summary>
  public float BfMeltSpeedMax { get; set; } = 2.0f;
  #endregion

  #region Blast furnace - extinguish residue
  /// <summary>Fraction of a pile's coke that survives at the bottom of the shaft, on the tuyeres.
  /// 0 = burned to nothing.</summary>
  public float BfBurnoutFuelRetainedBottom { get; set; } = 0f;

  /// <summary>Fraction of a pile's coke that survives at the top of the shaft, which the blast never
  /// reached. Everything between is interpolated by height.</summary>
  public float BfBurnoutFuelRetainedTop { get; set; } = 0.4f;
  #endregion

  #region Hearth sizing (the crucible pool)

  /// <summary>Metal units in one band of a hearth cell: one layer of 16 x 16 voxels at 2.5 u per
  /// voxel.</summary>
  public int HearthUnitsPerBand { get; set; } = 640;

  /// <summary>Band over the crucible course's floor where the pool starts; the sand bottom fills
  /// the bands under it and the iron tap's channel floor sits on it.</summary>
  public int HearthIronNotchBand { get; set; } = 2;

  /// <summary>Band the slag spout's channel floor sits at, and so the level the crucible
  /// overflows at while that tap is open.</summary>
  public int HearthSlagSpoutBand { get; set; } = 10;

  #endregion

  #region Blast furnace
  /// <summary>Temperature ( deg C) the hearth must reach (and hold) to start melting iron.</summary>
  public float BfIronMeltingPoint { get; set; } = 1482f;

  /// <summary>Degrees C over <see cref="BfIronMeltingPoint"/> at which a blast furnace's flame starts to tighten its
  /// shaft: past it the blast resistance <c>K</c> rises. Game-only.</summary>
  public float BfTightMarginC { get; set; } = 267f;

  /// <summary>Degrees C of flame past the tightening point that add one more <c>K</c> to the blast resistance. Game-only.</summary>
  public float BfTightSpanC { get; set; } = 100f;

  /// <summary>Temperature ( deg C) a puddling furnace works its charge at; a process temperature,
  /// not a melting point.</summary>
  public float PuddlingProcessTempC { get; set; } = 1400f;

  /// <summary>Chamber heat ( deg C) under which the iron come to nature is too stiff to gather into a ball. Keep under
  /// <see cref="PuddlingProcessTempC"/>: the difference is the time the shut damper leaves to gather a heat in.</summary>
  public float PuddlingGatherTempC { get; set; } = 1380f;

  /// <summary>Game hours a full puddling charge takes to melt down at the process temperature.</summary>
  [ExConfigRange(0.001)]
  public float PuddlingMeltHours { get; set; } = 0.25f;

  /// <summary>Game hours the boil takes at the process temperature while the bath is kept worked.</summary>
  [ExConfigRange(0.001)]
  public float PuddlingBoilHours { get; set; } = 0.6f;

  /// <summary>Game hours the same boil takes at the process temperature left alone; over <see cref="PuddlingBoilHours"/>.</summary>
  [ExConfigRange(0.001)]
  public float PuddlingBoilHoursUnworked { get; set; } = 0.8f;

  /// <summary>Game hours one rabble stroke keeps the bath worked.</summary>
  public float PuddlingStirHoldHours { get; set; } = 0.08f;

  /// <summary>Game hours the bath takes after the hold to settle, its iron burning from none to the full rate.</summary>
  public float PuddlingStirSettleHours { get; set; } = 0.02f;

  /// <summary>Share of the bath's iron a settled boiling bath burns to the cinder per game hour at the process temperature.</summary>
  public float PuddlingBoilWastePerHour { get; set; } = 2.5f;

  /// <summary>The same share for iron come to nature and not yet gathered.</summary>
  public float PuddlingNatureWastePerHour { get; set; } = 0.5f;

  /// <summary>Multiplies every puddling rate and the stir's clock; 0.5 runs the process at half speed.</summary>
  [ExConfigRange(0.001)]
  public float PuddlingPace { get; set; } = 1f;

  /// <summary>Tap cinder a set bath leaves: a puddling hearth gives it when the last of the bath is broken out of
  /// it, or when it is broken with a bath formed. Set cinder in any molten holder gives this many for every 75
  /// units, rounded down.</summary>
  public int PuddlingCinderPerHeat { get; set; } = 1;

  /// <summary>Largest chance, 0..1, that a hit on a set bath takes a lump of 75 u.</summary>
  public float PuddlingBreakLumpChance { get; set; } = 0.75f;

  /// <summary>Metal units in the bath over which the units left give the chance of a lump, while that is under
  /// <see cref="PuddlingBreakLumpChance"/>; over 0.</summary>
  [ExConfigRange(1)]
  public int PuddlingBreakLumpUnits { get; set; } = 3000;

  /// <summary>Chance, 0..1, that a hit which took no lump takes a chunk of 25 u rather than a bit of 5 u.</summary>
  public float PuddlingBreakChunkChance { get; set; } = 0.5f;

  /// <summary>Seconds between hits of the chisel on a set bath while it is held.</summary>
  public float PuddlingBreakHitSec { get; set; } = 0.5f;

  /// <summary>Seconds between strokes of the rabble. The paddle takes its clip's length a ball.</summary>
  public float PuddlingStrokeCooldownSec { get; set; } = 3f;

  /// <summary>Game hours a fired coke oven burns before it extinguishes. The firebox furnaces burn the
  /// fuel their stack draws instead.</summary>
  public float FireboxMaxFuelBurnHours { get; set; } = 10f;

  /// <summary>Game hours above the melting point before the coke oven transitions to the melting phase.
  /// The firebox furnaces read the chamber against their line each tick.</summary>
  public float FireboxMeltStartDelayHours { get; set; } = 2.5f;

  /// <summary>Game hours between melt cycles while melting.</summary>
  [ExConfigRange(1.0 / 120, 24)]
  public float FireboxMeltIntervalHours { get; set; } = 1f / 12f;

  /// <summary>Units of pool a tap considers per drain tick. Set to the molten network's own rate so tap,
  /// canal and bed move metal at one speed.</summary>
  public int TapDrainPerTick { get; set; } = 100;

  /// <summary>Fraction of those units that actually leave the iron taphole. Below 1 it models the notch
  /// throttling a full hearth.</summary>
  public float TapIronStackFactor { get; set; } = 1f;

  /// <summary>Fraction of those units that leave a tap as slag, at the cinder notch or at the cupola's iron
  /// tap. Higher than iron's: slag is thinner and runs freely.</summary>
  public float TapSlagStackFactor { get; set; } = 0.8f;
  #endregion

  #region Cupola furnace
  // The cupola is the blast furnace's core run as a scrap re-melter: cast iron out the lower tap,
  // slag out the upper.

  /// <summary>Temperature ( deg C) the hearth must reach and hold to melt cast iron - the near-eutectic
  /// remelt point, far below wrought iron's.</summary>
  public float CupolaCastIronMeltingPoint { get; set; } = 1200f;

  /// <summary>Molten cast iron (units) produced per <see cref="CupolaBlastMixPerMeltCycle"/> metal units charged.</summary>
  [ExConfigRange(0.1)]
  public float CupolaCastIronPerMeltCycle { get; set; } = 96f;

  /// <summary>Molten slag (units) produced per <see cref="CupolaBlastMixPerMeltCycle"/> metal units charged.</summary>
  public float CupolaSlagPerMeltCycle { get; set; } = 3.2f;

  /// <summary>Metal units the cupola's yield and slag keys are stated per.</summary>
  public int CupolaBlastMixPerMeltCycle { get; set; } = 100;

  /// <summary>Metal units the raceway renders per unit of carbon burned.</summary>
  [ExConfigRange(0.1)]
  public float CupolaMetalPerCarbonUnit { get; set; } = 62.4f;

  /// <summary>Gas heat capacity (charge units per degree) that one unit of carbon burned in the cupola's raceway makes.</summary>
  public float CupolaRacewayGasPerCarbonUnit { get; set; } = 100f;

  /// <summary>The cupola's <see cref="BfShaftGasTransferFrac"/>: share of the gas's remaining excess temperature one
  /// unit of the cupola's charge absorbs, per unit as there, before the scale by unit size.</summary>
  public float CupolaShaftGasTransferFrac { get; set; } = 0.02f;

  /// <summary>Blast resistance (kPa per (m3/s)^2 of free air) of the cupola, which burns coke only: the gauge reads
  /// <c>K Q^2</c>, a flat 3.447 kPa (Kirk's 8 oz) at the need of the cupola as drawn, 1038 L/s.</summary>
  public float CupolaBlastDemandK { get; set; } = 3.20f;

  /// <summary>Air (L/s) the cupola needs for each of its chargeable cells: Kirk's 40 in cupola takes 2199 cu ft a minute
  /// over the drawn 4 cells.</summary>
  public float CupolaBlastNeedPerCell { get; set; } = 259.4f;
  #endregion

  #region Firebox (reverberatory) furnaces
  // Capacity is stated per cell; the machine multiplies by its firebox cell count.

  /// <summary>Fuel units one firebox cell holds in a reverberatory hearth: the capacity the block
  /// info, the cold-charge loss and the charge walk size against. A hearth lights at any fill. Must stay at or under <see cref="FireboxLayersPerCell"/> x <see cref="FireboxUnitsPerLayer"/>.</summary>
  public int FireboxMixPerCell { get; set; } = 12;

  /// <summary>Fuel units one drawn layer of a firebox holds, per cell.</summary>
  public int FireboxUnitsPerLayer { get; set; } = 2;

  /// <summary>Drawn fuel layers in one firebox cell; pinned by the shape's six <c>CokeL*</c> elements.</summary>
  public int FireboxLayersPerCell { get; set; } = 6;

  /// <summary>Flame temperature ( deg C) at which a boiler's grate saturates its heating surface;
  /// below it the rate falls off linearly toward the saturation temperature.</summary>
  public float BoilerFuelDesignTemp { get; set; } = 1200f;

  /// <summary>Lowest burn temperature ( deg C) an item may declare and still be firebox fuel.</summary>
  public float BoilerFuelMinTemp { get; set; } = 1000f;

  /// <summary>Fraction of its own capacity a lit coke oven must still hold before it counts a
  /// disruption toward going out. The firebox furnaces do not read it.</summary>
  public float FireboxDisruptionFloorFraction { get; set; } = 0.5f;

  /// <summary>Heat (C) a full firebox machine's charge takes out of the fire.</summary>
  public float FireboxChargeLossFull { get; set; } = 100f;

  /// <summary>Heat (C) lost carrying the flame over the bridge to the work; a firebox machine
  /// whose work stands in the fuel bed overrides this to zero.</summary>
  public float ReverberatoryTransferLoss { get; set; } = 100f;
  #endregion

  #region Coke oven

  /// <summary>How hot a coke-oven chamber must be before the oven works its charge at all; an
  /// ignition heat, not a process temperature.</summary>
  [ExConfigRange(0, 2000)]
  public float CokeOvenLightC { get; set; } = 400f;

  /// <summary>Game hours a sealed chamber bakes before its coal becomes coke.</summary>
  [ExConfigRange(1.0 / 120, 720)]
  public float CokeOvenBakeHours { get; set; } = 12f;

  /// <summary>Share of a chamber's coal that survives as coke, applied by truncation as vanilla
  /// applies its own (<c>BECoalPile.cs:260</c>); 0.75 is vanilla's bituminous rate.</summary>
  [ExConfigRange(0.1, 1)]
  public float CokeOvenYieldFrac { get; set; } = 0.75f;

  /// <summary>Path fragments of the coals that coke, matched as substrings the way the firebox
  /// matches its fuels.</summary>
  public List<string> CokeOvenCokingCoals { get; set; } = ["bituminous"];

  #endregion

  #region Calcining kiln

  /// <summary>Blocks from each column's floor in which fuel burns.</summary>
  [ExConfigRange(1, 8)]
  public int KilnFireBlocks { get; set; } = 2;

  /// <summary>Fuel heat value (bituminous coal = 1.0) an open column burns per second.</summary>
  [ExConfigRange(0.00001, 1)]
  public float KilnFuelBurnPerSecond { get; set; } = 0.00125f;

  /// <summary>Degrees C a band gains per unit of fuel heat value per ore unit.</summary>
  [ExConfigRange(1, 100000)]
  public float KilnHeatPerFuelUnit { get; set; } = 14000f;

  /// <summary>Degrees C at or above which a band whose fuel is spent comes out roasted.</summary>
  [ExConfigRange(0, 2000)]
  public float KilnRoastC { get; set; } = 700f;

  /// <summary>Degrees C at which a band fuses to ore clinker; a band's heat is capped here.</summary>
  [ExConfigRange(0, 2000)]
  public float KilnClinkerC { get; set; } = 1050f;

  /// <summary>Degrees C at or above which a flint band whose fuel is spent comes out calcined; flint's vanilla smelting
  /// temperature.</summary>
  [ExConfigRange(0, 2000)]
  public float KilnCalcineC { get; set; } = 1000f;

  /// <summary>How hot the kiln's core must be before it counts as lit; an ignition heat, not a process
  /// temperature.</summary>
  [ExConfigRange(0, 2000)]
  public float KilnLightC { get; set; } = 400f;

  /// <summary>Degrees C per second a spent band, a banked column's bands and an out kiln's bands cool toward ambient.</summary>
  [ExConfigRange(0, 100)]
  public float KilnCoolPerSecond { get; set; } = 2f;

  /// <summary>Seconds with no fuel in the fire zone of any lit column before the kiln goes out.</summary>
  [ExConfigRange(1, 3600)]
  public float KilnFireOutSec { get; set; } = 60f;

  /// <summary>The share of an open eye's burn a column draws with its door shut and its register open.</summary>
  [ExConfigRange(0, 1)]
  public float KilnRegisterAirFactor { get; set; } = 0.5f;

  #endregion

  #region Crucible steel

  /// <summary>Heats a steel crucible gives before it is finished.</summary>
  [ExConfigRange(1, 100)]
  public int CruciblePotFirings { get; set; } = 3;

  /// <summary>Temperature (C) a crucible furnace has to reach before a pot melts.</summary>
  [ExConfigRange(500, 2500)]
  public float CrucibleMeltingPointC { get; set; } = 1600f;

  /// <summary>Heat (C) a full crucible hearth spends warming what it is carrying.</summary>
  [ExConfigRange(0, 500)]
  public float CrucibleChargeLoss { get; set; } = 50f;

  /// <summary>Blister-steel units one pot is charged with.</summary>
  [ExConfigRange(1, 1000)]
  public int CruciblePotChargeUnits { get; set; } = 110;

  /// <summary>Crucible-steel units one finished pot pours.</summary>
  [ExConfigRange(1, 1000)]
  public int CruciblePotYieldUnits { get; set; } = 100;

  /// <summary>Game hours a cold pot must be brought up gently before it will take the full fire; run
  /// with the damper shut.</summary>
  [ExConfigRange(1.0 / 120, 30)]
  public float CruciblePreheatHours { get; set; } = 2f;

  /// <summary>Game hours of melting one pot takes once the fire is at temperature.</summary>
  [ExConfigRange(1.0 / 120, 60)]
  public float CrucibleMeltHours { get; set; } = 5f;

  /// <summary>Game hours between melt cycles in a crucible furnace.</summary>
  [ExConfigRange(1.0 / 120, 5)]
  public float CrucibleMeltIntervalHours { get; set; } = 0.5f;

  #endregion

  #region Bedding floor
  /// <summary>Burden items one shovel dig takes from a cut bedding floor, at most.</summary>
  public int BeddingFloorDigItems { get; set; } = 16;
  #endregion

  #region Charge hopper drip
  // A hopper or door is a passthrough tank, not storage; the furnace it feeds decides acceptance.

  /// <summary>Drip units a charging tank (tunnel door, top hopper) earns each second while it has a target; an item is laid, one at a time on the column the furnace nominates at that moment, for its share of its box's drip time (<see cref="ChargeBurdenBoxSeconds"/>, <see cref="ChargeFuelBoxSeconds"/>). The cupola's door counts <see cref="CupolaDoorDropUnitsPerSecond"/> instead.</summary>
  public int ChargeDropPerSecond { get; set; } = 8;

  /// <summary>Seconds a full charging box of burden takes to drip at a blast furnace's door or a top hopper, whatever it holds.</summary>
  public float ChargeBurdenBoxSeconds { get; set; } = 1.5f;

  /// <summary>Seconds a full charging box of fuel takes to drip at a blast furnace's door or a top hopper, whatever it holds.</summary>
  public float ChargeFuelBoxSeconds { get; set; } = 4.5f;

  /// <summary>Column units a second the cupola's charging door drips, whatever form the metal or fuel is in: a metal box of 750 u in 1.5 s, a coke box in 4.5 s.</summary>
  public int CupolaDoorDropUnitsPerSecond { get; set; } = 500;

  // No pile cap or drop-depth key; a column's ceiling is its own chargeable cell count times
  // `ChargeItemsPerBand * BandsPerBlock`.
  #endregion

  #region Tunnel door
  /// <summary>Maximum burden (units) the tunnel head's charging door holds in its tank.</summary>
  public int TunnelDoorCapacity { get; set; } = 150;
  #endregion

  #region Top hopper
  // The top hopper drips at `ChargeDropPerSecond`.

  /// <summary>Maximum burden (units) the top hopper's tank holds; a placeholder until a playtest sets it.</summary>
  public int HopperTopCapacity { get; set; } = 128;
  #endregion

  #region Shaft charge columns
  /// <summary>Units one band of a shaft column holds, one item; a pile block is
  /// <see cref="ChargeColumn.BandsPerBlock"/> bands.</summary>
  [ExConfigRange(1)]
  public int ChargeItemsPerBand { get; set; } = 2;

  /// <summary>Metal (units) one remelt pile block accepts, on top of its coke.</summary>
  public int CupolaChargeMetalUnitsPerBlock { get; set; } = 3000;
  #endregion

  #region Recipe balance
  /// <summary>Active recipe cost level - <c>"normal"</c> or <c>"cheap"</c> - for everything this mod
  /// ships. Toggled in-game by <c>/exmod recipes iiex &lt;level&gt;</c>; the per-recipe numbers live in
  /// the separate <see cref="IiexRecipeConfig"/> catalogue.</summary>
  public string RecipeLevel { get; set; } = "normal";
  #endregion

  #region Twin-tub blower
  // The iron tier's only air source; its air follows the crank speed.

  /// <summary>Litres of air per second the blower pushes into its network at
  /// the drawn 10 rpm crank (axle speed 0.2094): Overman's wooden tubs at 22 voxels across and 8 to 10 strokes a
  /// minute (p. 396). The air a second follows the crank from there, 1,995.8 L/s at speed 1.</summary>
  public float TwinTubBlowerOutputPerSecond { get; set; } = 418f;

  /// <summary>Pressure (kPa over ambient) the blower can raise its network to: Overman's wooden limit
  /// (p. 426); the network reads it as <c>1 + kPa / 101.325</c> atm, under
  /// <see cref="RivetedPipeBurstPressure"/>.</summary>
  public float TwinTubBlowerCeilingKPa { get; set; } = 5.2f;

  /// <summary>Share of the crank's work that becomes air in the main: wooden tubs deliver 50-55 % (Overman,
  /// p. 426). The axle's load is the back-pressure of the main at the blast connector times the air a radian
  /// over this and <see cref="IronIndustryExpanded.Networks.Energy.NetworkUnit.TorqueNm"/>; it reads the
  /// furnace's last settle, which holds for one blower a main.</summary>
  [ExConfigRange(0.05, 1)]
  public float TwinTubBlowerShaftEfficiency { get; set; } = 0.525f;
  #endregion

  #region Flywheel (mechanical-energy storage)
  // Contributes rotational inertia to the energy MP network; reservoir capacity is
  // 1/2 I omega_max^2.

  /// <summary>Rotational inertia (kg*m^2) of the normal (3x3x1) flywheel: the rim, arms, bolts and boss of
  /// mp-megablock-flywheel-proposed.json as cast iron at 7,200 kg/m^3, about the shaft axis, to the nearest 100.</summary>
  [ExConfigRange(0.01, 1_000_000)] // inertia divides derived speed - must stay positive
  public float FlywheelInertiaNormal { get; set; } = 10_300f;

  /// <summary>Rotational inertia (kg*m^2) of the large (5x5x2) flywheel: the rim, arms, bolts and boss of
  /// mp-megablock-flywheellarge-proposed.json as cast iron at 7,200 kg/m^3, about the shaft axis, to the nearest
  /// 100.</summary>
  [ExConfigRange(0.01, 1_000_000)]
  public float FlywheelInertiaLarge { get; set; } = 155_300f;

  /// <summary>Standing torque (N*m) of the turning normal flywheel: 0.075 of its drawn weight at the radius of
  /// the bore of flywheel-boss-proposed.json, the journal friction of a plain bearing.</summary>
  [ExConfigRange(0, 10_000_000)]
  public float FlywheelStandingNormalNm { get; set; } = 749f;

  /// <summary>Standing torque (N*m) of the turning large flywheel: 0.075 of its drawn weight at the radius of the
  /// bore of flywheellarge-boss-proposed.json, the journal friction of a plain bearing.</summary>
  [ExConfigRange(0, 10_000_000)]
  public float FlywheelStandingLargeNm { get; set; } = 3_636f;

  /// <summary>Rotational inertia (kg.m^2) a single cast-iron main shaft cell adds to its run - the "Buffer"
  /// node's rotating mass; its own mass on its journals.</summary>
  [ExConfigRange(0, 1_000_000)]
  public float ShaftInertia { get; set; } = 2.8f;

  /// <summary>Working torque (N.m) a cast-iron main shaft cell carries without taking set.</summary>
  [ExConfigRange(1, 10_000_000)]
  public float ShaftRatingNm { get; set; } = 17000f;

  /// <summary>Working torque (N.m) a bevel junction carries across each geared face: the branch's mitre mesh, one
  /// size short of the main shaft's rating. The junction's main axis keeps <see cref="ShaftRatingNm"/>.</summary>
  [ExConfigRange(1, 10_000_000)]
  public float BevelBranchRatingNm { get; set; } = 4100f;

  /// <summary>Torque (N.m) at which a bevel gear's teeth part at once, a branch face's mesh ultimate; the main axis
  /// keeps <see cref="ShaftUltimateNm"/>.</summary>
  [ExConfigRange(1, 100_000_000)]
  public float BevelGearUltimateNm { get; set; } = 137000f;

  /// <summary>Torque (N.m) at which the teeth of an L16 pair part at once; the pair carries a tenth of it without
  /// strain.</summary>
  [ExConfigRange(1, 100_000_000)]
  public float LineGear16UltimateNm { get; set; } = 131000f;

  /// <summary>Torque (N.m), taken at the L11's shaft, at which the teeth of an L21 and L11 pair part at once; the pair
  /// carries a tenth of it without strain.</summary>
  [ExConfigRange(1, 100_000_000)]
  public float LineGear21UltimateNm { get; set; } = 87500f;

  /// <summary>Torque (N.m) at which a cast-iron main shaft cell parts at once: Rankine's f d^3 / 5.1 with f 30,000 and
  /// d 9.84 in.</summary>
  [ExConfigRange(1, 100_000_000)]
  public float ShaftUltimateNm { get; set; } = 634000f;

  /// <summary>Coulomb standing torque (N.m) of one main shaft cell's journals, constant with speed.</summary>
  [ExConfigRange(0, 100_000)]
  public float ShaftStandingNm { get; set; } = 32.5f;
  #endregion

  #region Breast wheel (the first prime mover on the iron shafting)
  // The drive law lives in BlockEntityBreastWheel; these are its page's numbers per size. The efficiencies, the
  // stream's flow and the journal friction are shared.

  /// <summary>Diameter (m) of the normal wheel; its rim sits half of it from the axle.</summary>
  [ExConfigRange(0.5, 50)]
  public float BreastWheelNormalDiameter { get; set; } = 5f;

  /// <summary>Diameter (m) of the large wheel; its rim sits half of it from the axle.</summary>
  [ExConfigRange(0.5, 50)]
  public float BreastWheelLargeDiameter { get; set; } = 7f;

  /// <summary>Fall (m) of the normal wheel from the pentrough's water to the tail race.</summary>
  [ExConfigRange(0.1, 50)]
  public float BreastWheelNormalFall { get; set; } = 3f;

  /// <summary>Fall (m) of the large wheel from the pentrough's water to the tail race.</summary>
  [ExConfigRange(0.1, 50)]
  public float BreastWheelLargeFall { get; set; } = 5f;

  /// <summary>Breadth (m) of the normal wheel, which is the water it takes at one stream a metre.</summary>
  [ExConfigRange(0.1, 50)]
  public float BreastWheelNormalBreadth { get; set; } = 1f;

  /// <summary>Breadth (m) of the large wheel, which is the water it takes at one stream a metre.</summary>
  [ExConfigRange(0.1, 50)]
  public float BreastWheelLargeBreadth { get; set; } = 3f;

  /// <summary>Ring to pinion tooth ratio of the normal wheel's rim gearing; the port turns this many times the wheel.</summary>
  [ExConfigRange(1, 20)]
  public float BreastWheelNormalRatio { get; set; } = 4f;

  /// <summary>Ring to pinion tooth ratio of the large wheel's rim gearing; the port turns this many times the wheel.</summary>
  [ExConfigRange(1, 20)]
  public float BreastWheelLargeRatio { get; set; } = 5.6f;

  /// <summary>Rated rim speed (m/s) of the normal wheel.</summary>
  [ExConfigRange(0.1, 10)]
  public float BreastWheelNormalRimSpeed { get; set; } = 1.4f;

  /// <summary>Rated rim speed (m/s) of the large wheel.</summary>
  [ExConfigRange(0.1, 10)]
  public float BreastWheelLargeRimSpeed { get; set; } = 1.4f;

  /// <summary>Diameter (m) of the normal wheel's axle journals, which the standing torque rides on.</summary>
  [ExConfigRange(0.01, 2)]
  public float BreastWheelNormalJournal { get; set; } = 0.25f;

  /// <summary>Diameter (m) of the large wheel's axle journals, which the standing torque rides on.</summary>
  [ExConfigRange(0.01, 2)]
  public float BreastWheelLargeJournal { get; set; } = 0.25f;

  /// <summary>Mass (kg) of the normal wheel's rotating ironwork, its drawn volume at 7,200 kg/m^3; its weight rides the journals and 0.8 of it turns at the rim.</summary>
  [ExConfigRange(100, 10_000_000)]
  public float BreastWheelNormalMass { get; set; } = 18798f;

  /// <summary>Mass (kg) of the large wheel's rotating ironwork, its drawn volume at 7,200 kg/m^3; its weight rides the journals and 0.8 of it turns at the rim.</summary>
  [ExConfigRange(100, 10_000_000)]
  public float BreastWheelLargeMass { get; set; } = 47846f;

  /// <summary>Water (m^3/s) one stream gives the pentrough, a metre of its breadth.</summary>
  [ExConfigRange(0.001, 100)]
  public float BreastWheelStreamFlow { get; set; } = 0.49f;

  /// <summary>Streams a run of plain running water at the intake is worth, one run to a block of the wheel's breadth;
  /// 0 to 1.</summary>
  [ExConfigRange(0, 1)]
  public float BreastWheelPlainRunShare { get; set; } = 0.1f;

  /// <summary>Depth (m) of the water in a full bucket of the normal wheel, its shroud's depth.</summary>
  [ExConfigRange(0.1, 5)]
  public float BreastWheelNormalBucketDepth { get; set; } = 0.625f;

  /// <summary>Depth (m) of the water in a full bucket of the large wheel, its shroud's depth.</summary>
  [ExConfigRange(0.1, 5)]
  public float BreastWheelLargeBucketDepth { get; set; } = 0.5625f;

  /// <summary>Breadth (m) of a wheel that its shrouds and bucket sides take from the water: the bucket's clear breadth is the wheel's breadth less this.</summary>
  [ExConfigRange(0, 1)]
  public float BreastWheelBucketSideClearance { get; set; } = 0.16f;

  /// <summary>Useful effect of the ventilated breast wheel, the water's power at the rim (Fairbairn p. 177).</summary>
  [ExConfigRange(0.01, 1)]
  public float BreastWheelEfficiency { get; set; } = 0.78f;

  /// <summary>Efficiency of the rim gearing's mesh, taken off the rim's power before the port.</summary>
  [ExConfigRange(0.01, 1)]
  public float BreastWheelMeshEfficiency { get; set; } = 0.98f;

  /// <summary>Coulomb friction coefficient of the wheel's axle journals under its weight.</summary>
  [ExConfigRange(0, 1)]
  public float BreastWheelJournalFriction { get; set; } = 0.075f;
  #endregion

  #region Rolling mill (the first mpenergy consumer)
  // The physics lives in RollingPass; these are the balance levers.

  /// <summary>Stock temperature (C) at or above which iron rolls at its hot flow stress; below it the
  /// stand's torque climbs.</summary>
  [ExConfigRange(0, 3000)]
  public float RollingTempC { get; set; } = 900f;

  /// <summary>How much harder fully-cold stock resists than hot stock (the flow-stress multiplier).</summary>
  [ExConfigRange(1, 1000)]
  public float RollingColdStressMultiplier { get; set; } = 10f;

  /// <summary>Degrees below <see cref="RollingTempC"/> over which the stock climbs from hot flow stress
  /// to the full <see cref="RollingColdStressMultiplier"/>; the default reaches it at the ambient.</summary>
  [ExConfigRange(1, 3000)]
  public float RollingColdSpanC { get; set; } = 880f;

  /// <summary>Hot flow stress of the stock in joules per voxel^3 displaced (N.m per voxel^3 per radian of
  /// roll), 4.10 MPa: the plate pile's round (20 wide, 0.25 draft, the wide set's rolls of radius 3.0) draws
  /// 15 kN.m, inside the 17 kN.m the bare coupling carries while the pile is hot; the reference pass, 3 wide
  /// at a 0.25 draft on rolls of radius 3.7, draws 2,775 N.m. An empty stand draws nothing.</summary>
  [ExConfigRange(0, 1_000_000)]
  public float RollingHotFlowStress { get; set; } = 1000f;

  /// <summary>Coulomb standing torque (N.m) of the mill's input shaft, one main cell's, constant with speed.</summary>
  [ExConfigRange(0, 1_000_000)]
  public float RollingStandingNm { get; set; } = 32.5f;

  /// <summary>How fast the stock sheds its excess heat, per unit of surface area per unit volume
  /// (<c>RollingPass.AreaOverVolume</c>).</summary>
  [ExConfigRange(0, 10)]
  public float RollingCoolRate { get; set; } = 0.005f;

  /// <summary>How fast a piece on a reheat hearth takes the furnace's heat up, per game hour and per
  /// unit of surface area per unit volume - the soaking half of <see cref="RollingCoolRate"/>'s law.</summary>
  [ExConfigRange(0, 1200)]
  public float ReheatRateKPerHour { get; set; } = 2.4f;

  /// <summary>The factor on a piece's soak rate in the hollow fire while a leaf its place needs is lifted:
  /// the heat that goes out of the open mouth.</summary>
  [ExConfigRange(0, 1)]
  public float HollowFireOpenDoorSoak { get; set; } = 0.5f;

  /// <summary>The air a stack at full draught draws through the hollow fire's coke, in the blast's extra-oxygen
  /// unit.</summary>
  [ExConfigRange(0, 0.643)]
  public float HollowFireStackX { get; set; } = 0.1875f;

  /// <summary>Ambient temperature (C) the stock cools toward on the mill floor.</summary>
  [ExConfigRange(-50, 500)]
  public float RollingAmbientC { get; set; } = 20f;
  #endregion

  #region Shear (the crop station that ends every mill schedule)

  /// <summary>Hot shear strength of the stock in joules per voxel^3 cut: a cut's energy is this times the
  /// section cut times the depth cut (the piece's width x thickness x thickness). A 1 x 1 bar off a pile takes 10.5 kJ.</summary>
  [ExConfigRange(0, 10_000_000)]
  public float ShearHotStrength { get; set; } = 10_500f;

  /// <summary>How much more energy a cut below rolling heat takes than a hot one.</summary>
  [ExConfigRange(1, 100)]
  public float ShearColdMultiplier { get; set; } = 2f;

  /// <summary>Hot cut strength of the stock at a fastener bench in joules per voxel^3 cut: the bolt cutter's thread
  /// takes twice this per voxel^3 cut. The thread's torque and the standing torque of the bench's side of the line
  /// must stay under the 2-to-1 belt's cap (<c>MpBeltCapSize1Nm</c> stepped up to a size 2 pulley). The nail cut has
  /// <see cref="BenchNailHotStrength"/> of its own.</summary>
  [ExConfigRange(0, 10_000_000)]
  public float BenchHotStrength { get; set; } = 190f;

  /// <summary>Hot cut strength of the stock at the nail cutter in joules per voxel^3 cut: the nail cut's energy is
  /// this times the plate's section and depth. The size 2 belt's cap (<c>MpBeltCapSize2Nm</c>) and the size 1
  /// belt's, stepped up from a size 2 pulley, are what the cut's torque must stay under; the nail plate's cut takes
  /// 225 J at 20 C.</summary>
  [ExConfigRange(0, 10_000_000)]
  public float BenchNailHotStrength { get; set; } = 90f;

  /// <summary>Hot flow stress of the stock at the riveter's header in joules per voxel^3 upset: a head's energy is
  /// this times the volume upset. The hottest heading's torque and the standing torque of the bench's side of the line
  /// (nine cells at 32.5 N*m) must stay under the 2-to-1 belt's cap (<c>MpBeltCapSize1Nm</c> stepped up to a size 2
  /// pulley): a rivet head takes 210 J hot.</summary>
  [ExConfigRange(0, 10_000_000)]
  public float BenchHotFlowStress { get; set; } = 140f;

  /// <summary>Rotational inertia (kg*m^2) of the nail machine's drawn wheel: rim, spokes and hub in cast iron at
  /// 7,200 kg/m^3.</summary>
  [ExConfigRange(0, 1_000_000)]
  public float NailWheelInertia { get; set; } = 24.35f;

  /// <summary>Coulomb standing torque (N.m) of the shear's input shaft, one main cell's, constant with speed.</summary>
  [ExConfigRange(0, 1_000_000)]
  public float ShearStandingNm { get; set; } = 32.5f;

  /// <summary>Coulomb standing torque (N.m) of a fastener bench's input shaft, one main cell's, constant with
  /// speed.</summary>
  [ExConfigRange(0, 1_000_000)]
  public float BenchStandingNm { get; set; } = 32.5f;
  #endregion

  #region Burden grades
  /// <summary>Named burden grades, matched by flux band (fractions 0..1 of the total mix); the
  /// classifier returns the first profile whose band contains the mix's flux fraction.</summary>
  public List<BurdenProfile> BurdenProfiles { get; set; } =
  [
    // Burden is graded by flux alone. Bands are inclusive on both ends and scanned in order; do
    // not sort this list.
    new()
    {
      Key = "underfluxed",
      MaxFlux = 0.03f,
      MaxFluxCoke = 0.045f,
    },
    new()
    {
      Key = "standard",
      MinFlux = 0.03f,
      MaxFlux = 0.08f,
      MinFluxCoke = 0.045f,
      MaxFluxCoke = 0.20f,
    },
    new()
    {
      Key = "overfluxed",
      MinFlux = 0.08f,
      MinFluxCoke = 0.20f,
    },
  ];
  #endregion

  #region Steam
  /// <summary>Litres of steam produced by boiling one litre of water, and the ratio steam condenses back at.</summary>
  [ExConfigRange(1, 100_000)] // divisor when steam condenses - must stay positive
  public float SteamExpansionFactor { get; set; } = 16f;

  /// <summary>Exponent of the saturated-steam temperature curve: steam temperature ( deg C) =
  /// <see cref="BoilingPoint"/> x (gaugePressure + 1)^exponent (absolute pressure in atm).</summary>
  public float SteamSaturationExponent { get; set; } = 0.25f;
  #endregion

  #region Boiler (shared FSM values - every boiler variant, LP and HP)
  // Each variant's own stat table lives with the variant.

  /// <summary>Max output-network pressure (atm) a boiler can vent exhaust into; above it the fire goes out.</summary>
  public float ExhaustMaxOutputPressure { get; set; } = 0.8f;

  /// <summary>Seconds a boiler may sit over its choke pressure (still firing, nowhere to vent) before it explodes.</summary>
  public float BoilerOverpressureSeconds { get; set; } = 30f;

  /// <summary>Seconds of heating up (water present and coal lit) before the boiler starts boiling.</summary>
  public float BoilerHeatUpSeconds { get; set; } = 180f;

  /// <summary>Grace seconds the boiler keeps running after the fire dies (or water leaves range) before it shuts down.</summary>
  public float BoilerShutdownDelaySeconds { get; set; } = 10f;

  /// <summary>Internal steam (L/s) that condenses back to water once the boiler has shut down.</summary>
  public float BoilerShutdownCondenseRate { get; set; } = 200f;

  /// <summary>Fraction of the vessel capacity the automatic pump intake fills to. Manual pouring is
  /// not capped by it and can still reach the boil-water ceiling.</summary>
  [ExConfigRange(0, 1)]
  public float BoilerWaterIntakeFillFraction { get; set; } = 0.5f;

  /// <summary>Maximum rate (L/s) the boiler draws water from its feed network through the automatic intake.</summary>
  public float BoilerWaterIntakeRate { get; set; } = 20f;

  /// <summary>Exhaust (L/s) a burning boiler vents into its exhaust network - fixed for every boiler variant.</summary>
  public float BoilerExhaustPerSecond { get; set; } = 16f;

  /// <summary>Seconds a boiler may sit choked (fire lit but its exhaust outlet backed up to the vent-pressure cap) before its fuel pile is snuffed out.</summary>
  public float BoilerChokeExtinguishSeconds { get; set; } = 10f;

  /// <summary>A boiler burst shatters every block in its radius below this resistance (pipes, ports,
  /// coal piles, soft terrain); keep under 45.</summary>
  public float BoilerBlastResistanceThreshold { get; set; } = 20f;

  /// <summary>Fraction (0..1) of the boiler's construction materials scattered as salvage when it
  /// bursts; lower than <see cref="RccBrokenDropsRatio"/>, the share returned of the expendables when a machine is broken.</summary>
  [ExConfigRange(0, 1)]
  public float BoilerExplosionDropRatio { get; set; } = 0.4f;

  /// <summary>Fraction (0..1) returned of the expendable construction materials (bricks, mortar, clay, sand, lime,
  /// nails and rivets) when a staged machine is broken; every other ingredient returns whole, and a burst uses
  /// <see cref="BoilerExplosionDropRatio"/>. Player-tunable; applied live on the next break.</summary>
  [ExConfigRange(0, 1)]
  public float RccBrokenDropsRatio { get; set; } = 0.8f;

  /// <summary>Internal steam (L/s) an open lid vents to atmosphere.</summary>
  public float BoilerLidVentRate { get; set; } = 200f;

  /// <summary>Internal steam (L/s) bled to atmosphere when the steam outlet has no pipe attached;
  /// an unattached outlet vents instead of pressurising.</summary>
  public float BoilerSteamLeakRate { get; set; } = 16f;

  /// <summary>Rendered water-surface height (block units) while the boiler holds some water
  /// but is below its operating threshold - kept below the flue tubes.</summary>
  [ExConfigRange(0, 1)]
  public float BoilerWaterSurfaceLowLevel { get; set; } = 0.2f;

  /// <summary>Rendered water-surface height (block units) once the boiler holds enough water to
  /// operate; kept just under a full block to avoid z-fighting.</summary>
  [ExConfigRange(0, 1)]
  public float BoilerWaterSurfaceHighLevel { get; set; } = 0.99f;

  /// <summary>Extra steam (L) flashed per litre of admitted water per atm of feed-water pressure
  /// above 1 atm, so pumped water raises a boiling boiler's steam pressure toward a burst.</summary>
  public float WaterPressureSteamBoost { get; set; } = 1f;
  #endregion

  #region Cornish boiler
  /// <summary>Total internal capacity (L) of the Cornish boiler.</summary>
  public float CornishBoilerCapacity { get; set; } = 1600f;

  /// <summary>Minimum water (L) the Cornish boiler needs to begin heating/boiling.</summary>
  public float CornishBoilerMinBoilWater { get; set; } = 300f;

  /// <summary>Maximum water (L) the Cornish boiler will hold/boil.</summary>
  public float CornishBoilerMaxBoilWater { get; set; } = 1000f;

  /// <summary>Steam (L/s) the Cornish boiler produces while boiling at full tilt.</summary>
  public float CornishBoilerSteamPerSecond { get; set; } = 64f;

  /// <summary>Steam pressure (atm) the Cornish boiler chokes at - above the Watt engine's 4 atm
  /// break, so a pressure valve between boiler and engine is mandatory.</summary>
  public float CornishBoilerMaxOutputPressure { get; set; } = 5.0f;

  public int CornishBoilerExplosionRadius { get; set; } = 3;

  /// <summary>Steam (L/s) a fitted safety valve blows off while open.</summary>
  public float SafetyValveVentRate { get; set; } = 128f;

  /// <summary>Pressure (atm) under its setting at which an open safety valve reseats.</summary>
  public float SafetyValveBlowdown { get; set; } = 0.05f;

  /// <summary>Safety valve setting (atm) at notch 0.</summary>
  public float SafetyValveLowestPressure { get; set; } = 3.0f;

  /// <summary>Safety valve setting step (atm) per notch.</summary>
  [ExConfigRange(0.01)]
  public float SafetyValveNotchPressure { get; set; } = 0.5f;
  #endregion

  #region Engines + sub-machines
  /// <summary>Inlet pressure (atm) at/above which the Watt engine runs.</summary>
  public float WattEngineEngagePressure { get; set; } = 2.0f;

  /// <summary>Inlet pressure (atm) above which the Watt engine wears toward a break.</summary>
  public float WattEngineBreakPressure { get; set; } = 4.0f;

  /// <summary>Power a Watt engine delivers while running.</summary>
  public float WattEngineMaxPower { get; set; } = 0.3f;

  /// <summary>Steam (L/s) a Watt engine consumes while running.</summary>
  public float WattEngineSteamRate { get; set; } = 30f;

  /// <summary>Hot condensed water (L/s) a Watt engine spits out its outlet while running.</summary>
  public float WattEngineWaterRate { get; set; } = 1f;

  /// <summary>Steam-engine efficiency: an engine sets its sub-machine's output pressure
  /// (pump water, air blower) to its inlet steam pressure times this fraction.</summary>
  [ExConfigRange(0, 1)]
  public float SteamEngineEfficiency { get; set; } = 0.75f;

  /// <summary>Seconds an engine may run above its band before it breaks and needs repairing.</summary>
  public float EngineOverPressureSeconds { get; set; } = 60f;

  /// <summary>Nominal MP-network speed (fraction of the vanilla rotor's top speed) a generator holds
  /// while its load is within the engine's rated capacity; lighter loads cannot push past it,
  /// heavier loads drag it below.</summary>
  public float MpRatedSpeed { get; set; } = 0.733f;

  /// <summary>MP load, in network units (35 kW each), an engine's generator holds at
  /// <see cref="MpRatedSpeed"/> per unit of engine power; load past the rated amount slows the
  /// network (speed = budget / load), past double it the engine stalls. The Watt at full power
  /// (0.3) budgets 0.3 x 3.13 x 0.733 = 0.688 units, 24.1 kW.</summary>
  public float MpLoadPerEnginePower { get; set; } = 3.13f;

  /// <summary>Water (L/s) the engine fluid pump moves per unit of mechanical power (Watt 0.3 to 5 L/s,
  /// Cornish 0.2/0.4/0.8 to 3.3/6.7/13.3 L/s).</summary>
  public float PumpWaterPerSecond { get; set; } = 16.67f;

  /// <summary>Water (L/s) the manual (hand-cranked) fluid pump transfers from its intake line to its
  /// output line at a fixed 1 atm. Slower than the engine pump; feeds a boiler at startup.</summary>
  public float ManualPumpWaterPerSecond { get; set; } = 2f;

  /// <summary>A fluid intake only draws water when the whole cube of this depth directly below it is water.</summary>
  public int FluidIntakeWaterDepth { get; set; } = 3;

  /// <summary>An intake is disabled if another intake sits within this many blocks (Euclidean).</summary>
  public float FluidIntakeExclusionRange { get; set; } = 6f;
  #endregion

  #region Steam condenser
  /// <summary>Steam (L/s) a condenser pulls from its (north) steam line and condenses.</summary>
  public float CondenserSteamPerSecond { get; set; } = 30f;

  /// <summary>Water (L/s) the condenser passes through its W-E water line (the through-flow cap).</summary>
  public float CondenserWaterThroughput { get; set; } = 50f;
  #endregion
}

/// <summary>One named burden grade: a lang-keyed label (<c>iiex:burden-profile-{Key}</c>) plus an
/// inclusive flux band (fraction 0..1 of the total mix). Pure data; the classifier lives in
/// <see cref="Structures.BeddingFloor.Burden"/>.</summary>
public class BurdenProfile {
  /// <summary>Grade key; the bedding floor readout and the tooltip show <c>iiex:burden-profile-{Key}</c>.</summary>
  public string Key { get; set; } = "";

  public float MinFlux { get; set; }
  public float MaxFlux { get; set; } = 1f;

  /// <summary><see cref="MinFlux"/> on coke, read by <see cref="Structures.Furnaces.BlastFurnace.BurdenFlux"/>; null for the
  /// same edge as on charcoal.</summary>
  public float? MinFluxCoke { get; set; }

  /// <summary><see cref="MaxFlux"/> on coke, as <see cref="MinFluxCoke"/>.</summary>
  public float? MaxFluxCoke { get; set; }
}
