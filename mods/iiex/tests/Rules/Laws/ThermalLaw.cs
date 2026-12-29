using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block entity that saves a temperature or a fire, reads the climate or an air main, or
/// works out heat itself holds the kit part that answers for it. A trigger is a saved key of
/// <see cref="TreeKeyGoldenTests"/> naming temp, lit or heat, or a call in the source of the type and its iiex
/// bases; a part counts as a field or property of the type, or of an iiex object it holds.</summary>
public class ThermalLaw {
  private static readonly Assembly Mod = typeof(FurnaceCellRoles).Assembly;

  private static readonly Regex Keys = new(
    "temp|lit|heat",
    RegexOptions.IgnoreCase
  );

  private static readonly Regex Calls = new(
    @"\b(?<call>GetClimateAt|BlastMainDraw)\b|\b(?<call>HeatCooling|HeatFlow)\."
  );

  // The parts that answer a trigger, by the trigger's name; a name matched by no row is answered by none.
  private static readonly (string Trigger, Type[] Parts)[] Answers =
  [
    ("^(internalTemp|hbPreheat|hbBlastTemp)$", [typeof(HeatBody)]),
    (
      "^(firebox\\w*Lit|fireplaceLit)$",
      [typeof(BEBehaviorFuelBed), typeof(FuelBeds), typeof(Fire)]
    ),
    ("^lit$", [typeof(Fire)]),
    ("^(placeHeat\\d|fettleHeat)$", [typeof(SoakBed)]),
    ("[sS]treamTemperature$", [typeof(TapPort)]),
    ("^segTemps$", [typeof(ChargeShaft)]),
    ("^poolTemps$", [typeof(HearthPool)]),
    (
      "^(HeatCooling|HeatFlow)$",
      [typeof(HeatBody), typeof(BankCurve), typeof(SoakBed)]
    ),
  ];

  private static readonly (
    string Type,
    string[] Triggers,
    string Reason
  )[] Excuses =
  [
    (
      "BlockEntityBoilerCornish",
      ["lit", "heatingSeconds"],
      "its own fire, counted in seconds of burn, with no temperature"
    ),
    (
      "BlockEntityPipeSegment",
      ["temp"],
      "the gas temperature of the pipe network"
    ),
    ("BlockEntityValve", ["temp"], "a pipe segment's gas temperature"),
    ("BlockEntityPressureValve", ["temp"], "a pipe segment's gas temperature"),
    ("BlockEntityTwinTubMPBlower", ["temp"], "the air in its pipe cell"),
    ("BlockEntityIndicator", ["temp"], "a reading of the pipe it stands on"),
    (
      "BlockEntityMoltenCanal",
      ["cellTemperature", "passedTemperature"],
      "molten metal cools in its hold"
    ),
    (
      "BlockEntityMoltenCanalStart",
      ["cellTemperature", "passedTemperature"],
      "molten metal cools in its hold"
    ),
    (
      "BlockEntityMoltenCanalSlopeRunner",
      ["mc_temp", "streamTemperature"],
      "molten metal cools in its hold"
    ),
    (
      "BlockEntityMoltenCanalTap",
      ["cellTemperature", "passedTemperature", "sp_temp", "streamTemperature"],
      "molten metal cools in its hold"
    ),
    ("BlockEntityMoltenPuddle", ["mc_temp"], "spilt metal cools in its hold"),
    (
      "BlockEntityLadle",
      ["nozzleStreamTemperature"],
      "the pour of a molten holder"
    ),
    (
      "BlockEntityLadleSupport",
      ["lipStreamTemperature", "mc_temp"],
      "molten metal cools in its hold"
    ),
    (
      "BlockEntitySandCastingBed",
      ["mc_temp"],
      "molten metal cools in its hold"
    ),
    (
      "BlockEntitySandCastingCell",
      ["mc_temp", "streamTemperature", "secondStreamTemperature"],
      "molten metal cools in its hold"
    ),
    (
      "BlockEntitySandCastingFloorFlask",
      ["mc_temp", "streamTemperature", "secondStreamTemperature"],
      "molten metal cools in its hold"
    ),
    (
      "BlockEntitySandCastingLongFlask",
      ["mc_temp", "streamTemperature", "secondStreamTemperature"],
      "molten metal cools in its hold"
    ),
    (
      "BlockEntityCastMold",
      ["moldTemp"],
      "a casting cools at the fixed ambient"
    ),
    (
      "BlockEntityCrucibleHearth",
      ["hole0preheat", "hole1preheat", "hole2preheat", "hole3preheat"],
      "each pot hole warms by itself"
    ),
    ("BlockEntityCalciningKiln", ["kilnLit"], "the kiln's own drawn flag"),
    ("BlockEntityDesignTable", ["dt_lit"], "a lamp, no heat"),
    ("BlockEntityLedger", ["dt_lit"], "a lamp, no heat"),
    ("BlockEntityOfficeTable", ["dt_lit"], "a lamp, no heat"),
    (
      "BlockEntityRollingMill",
      ["rmTemp"],
      "the heat of the piece in the rolls"
    ),
    ("BlockEntityShear", ["shearTempC"], "the heat of the bar on the bed"),
  ];

  private const BindingFlags Own =
    BindingFlags.Instance
    | BindingFlags.Public
    | BindingFlags.NonPublic
    | BindingFlags.DeclaredOnly;

  private static IEnumerable<Type> Members(Type type) {
    for (
      Type? t = type;
      t != null && t != typeof(BlockEntity) && t != typeof(object);
      t = t.BaseType
    ) {
      foreach (FieldInfo field in t.GetFields(Own))
        yield return field.FieldType;
      foreach (PropertyInfo property in t.GetProperties(Own))
        yield return property.PropertyType;
    }
  }

  private static HashSet<Type> Held(Type type) {
    var held = new HashSet<Type>();
    foreach (Type member in Members(type)) {
      held.Add(member);
      if (
        member.Assembly == Mod
        && !typeof(BlockEntity).IsAssignableFrom(member)
      )
        held.UnionWith(Members(member));
    }
    return held;
  }

  // One line "Type trigger" per trigger of an entity that none of the parts it holds answers.
  public static IEnumerable<string> Unanswered(
    IEnumerable<(
      string Type,
      IEnumerable<string> Saved,
      string Source,
      IReadOnlySet<Type> Held
    )> entities
  ) {
    foreach (var (type, saved, source, held) in entities) {
      string code = Regex.Replace(source, @"//[^\n]*|/\*[\s\S]*?\*/", "");
      IEnumerable<string> triggers = saved
        .Select(line => line.Split(':')[0].Split('/')[^1])
        .Where(key => Keys.IsMatch(key))
        .Concat(Calls.Matches(code).Select(m => m.Groups["call"].Value))
        .Distinct();
      foreach (string trigger in triggers)
        if (
          !Answers.Any(a =>
            Regex.IsMatch(trigger, a.Trigger) && a.Parts.Any(held.Contains)
          )
        )
          yield return $"{type} {trigger}";
    }
  }

  private static Dictionary<string, string> Sources() {
    var sources = new Dictionary<string, string>();
    foreach (
      string file in Directory.GetFiles(
        Path.Combine(RepoPaths.Mod("iiex"), "src"),
        "*.cs",
        SearchOption.AllDirectories
      )
    ) {
      string text = File.ReadAllText(file);
      foreach (
        string name in Regex
          .Matches(text, @"^[\w ]*\bclass (\w+)", RegexOptions.Multiline)
          .Select(m => m.Groups[1].Value)
          .Distinct()
      )
        sources[name] = sources.GetValueOrDefault(name, "") + text;
    }
    return sources;
  }

  private static string SourceOf(
    Type type,
    IReadOnlyDictionary<string, string> sources
  ) {
    string text = "";
    for (Type? t = type; t != null && t.Assembly == Mod; t = t.BaseType)
      text += sources[t.Name];
    return text;
  }

  // Fails when an entity gains a saved temperature or fire, or a climate or main read, that no part of
  // the kit answers, or an excuse no longer matches (mutant: a GetClimateAt in the twin-tub blower).
  [Fact]
  public void Every_thermal_block_entity_holds_the_kit() {
    Type[] types =
    [
      .. TreeKeyGoldenTests.Types().Where(t => t.Assembly == Mod),
    ];
    Premise.NotEmpty(types, "iiex block entities");
    var sources = Sources();
    string goldens = Path.Combine(
      RepoPaths.Mod("iiex"),
      "tests",
      "Data",
      "goldens",
      "iiex",
      "treekeys"
    );

    FindingLists.Assert(
      Unanswered(
        types.Select(t =>
          (
            t.Name,
            (IEnumerable<string>)
              File.ReadAllLines(Path.Combine(goldens, $"{t.Name}.txt")),
            SourceOf(t, sources),
            (IReadOnlySet<Type>)Held(t)
          )
        )
      ),
      new Dictionary<string, string>(),
      Excuses
        .SelectMany(e =>
          e.Triggers.Select(trigger => ($"{e.Type} {trigger}", e.Reason))
        )
        .ToDictionary(e => e.Item1, e => e.Reason)
    );
  }

  [Theory]
  [PlantedDefect(typeof(ThermalLaw), nameof(Unanswered))]
  [InlineData("internalTemp:float", "", null, "Planted internalTemp")]
  [InlineData("internalTemp:float", "", typeof(HeatBody), "")]
  [InlineData("fireboxLit:bool", "", typeof(Fire), "")]
  [InlineData("lit:bool", "", typeof(BEBehaviorFuelBed), "Planted lit")]
  [InlineData("column/segTemps:floatarray", "", typeof(ChargeShaft), "")]
  [InlineData("cz:int", "// GetClimateAt", null, "")]
  [InlineData("temp:float", "GetClimateAt(pos)", null, "Planted temp")]
  [InlineData(
    "",
    "GetClimateAt(pos)",
    typeof(HeatBody),
    "Planted GetClimateAt"
  )]
  [InlineData("", "BlastMainDraw.Draw()", null, "Planted BlastMainDraw")]
  [InlineData("", "HeatFlow.Approach()", typeof(BankCurve), "")]
  [InlineData("", "HeatCooling.Cool()", null, "Planted HeatCooling")]
  public void A_thermal_entity_without_its_part_is_found(
    string key,
    string source,
    Type? part,
    string first
  ) {
    var held = new HashSet<Type>();
    if (part != null)
      held.Add(part);
    string[] saved = key == "" ? [] : [key];

    Assert.Equal(
      first,
      Unanswered([("Planted", saved, source, held)]).FirstOrDefault() ?? ""
    );
  }
}
