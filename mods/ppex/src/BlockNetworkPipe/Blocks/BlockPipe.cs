using System.Collections.Generic;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace PipesAndPowerExpanded.BlockNetworkPipe.Blocks;

/// <summary>
/// The base ppex pipe block: a self-orienting node of Industry's "pipe" network with ppex's
/// burst ratings, no throughput cap, and a joint that couples only to other ppex pipes.
/// </summary>
[BlockRegister]
public partial class BlockPipe
  : ExpandedLib.Industry.Pipes.BlockPipe,
    IPipeEndRule {
  /// <summary>The joint family every ppex pipe presents; no Industry tier registers it, so ppex
  /// and Industry pipes never share a run.</summary>
  public const string PpexJoint = "ppex";

  /// <summary>
  /// Pipe metal from the <c>material</c> variant (iron/steel). Blocks without the
  /// variant (brick passthrough/outlet) read as iron.
  /// </summary>
  public string Material => Variant["material"] ?? "iron";

  /// <summary>
  /// Pressure (atm) above which this pipe bursts - the weakest pipe limits a run.
  /// Iron 5, steel 10.
  /// </summary>
  public override float BurstPressure =>
    Material switch {
      "steel" => PpexValues.SteelPipeBurstPressure,
      _ => PpexValues.IronPipeBurstPressure,
    };

  /// <summary>
  /// Whether this pipe takes part in over-pressure failure. Only a plain pipe segment - the four
  /// structural variants of the base <see cref="BlockPipe"/> class (straight/bend/tjunction/
  /// xjunction) - bursts and caps a run's pressure. Every specialised pipe (valve, outlet,
  /// passthrough, tuyere, …) is a subclass and is exempt: it neither bursts nor limits the
  /// pressure, so a new subclass is non-bursting by default unless it deliberately opts back in.
  /// </summary>
  public override bool CanBurst => GetType() == typeof(BlockPipe);

  /// <summary>Unlimited: a ppex run passes whatever its producers push.</summary>
  public override float MaxThroughput => float.MaxValue;

  /// <summary>Always <see cref="PpexJoint"/>.</summary>
  public override string JointFamily => PpexJoint;

  public bool IsEndShut(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    BlockFacing face
  ) => PipeEnds.IsShut(blockAccessor, this, pos, face);

  /// <summary>Writes the leak, the throughput and the pressure of the run. The pressure is
  /// gauge.</summary>
  public override bool WriteRunInfo(BlockEntityPipe pipe, StringBuilder dsc) {
    if (pipe.OpenEnds > 0 && pipe.Volume > 0f)
      dsc.AppendLine(Lang.Get("exlib:pipe-info-leaking"));

    if (
      !pipe.IsLiquid
      && (
        pipe.MaxVolume <= 0f || (pipe.Medium.Length == 0 && pipe.FlowRate <= 0f)
      )
    ) {
      dsc.AppendLine(Lang.Get("exlib:pipe-info-empty"));
      return true;
    }

    string medium =
      pipe.Medium.Length > 0 ? pipe.Medium.ToLowerInvariant() : "unknown";
    dsc.AppendLine(
      Lang.Get(
        "ppex:pipe-info-flow",
        ExMeasure.FlowRate(pipe.FlowRate),
        Lang.Get("exlib:pipe-medium-" + medium),
        ExMeasure.Temperature(pipe.Temperature, "F1")
      )
    );
    if (pipe.Volume > 0f)
      dsc.AppendLine(
        Lang.Get(
          "exlib:pipe-info-pressure",
          ExMeasure.Pressure(ExMeasure.GaugeAtm(pipe.Pressure))
        )
      );
    if (!pipe.IsLiquid && CanBurst && pipe.Pressure >= BurstPressure - 0.001f)
      dsc.AppendLine(Lang.Get("exlib:pipe-info-overpressure"));
    return true;
  }

  public override Dictionary<string, string[]> AllowedOrientations { get; } =
    new()
    {
      { "straight", ["ns", "we", "ud"] },
      {
        "bend",
        ["nw", "se", "en", "ws", "un", "us", "uw", "ue", "dn", "ds", "dw", "de"]
      },
      {
        "tjunction",
        [
          "uns",
          "uwe",
          "dns",
          "dwe",
          "nes",
          "esw",
          "swn",
          "wne",
          "dnu",
          "deu",
          "dsu",
          "dwu",
        ]
      },
      { "xjunction", ["nswe", "nsud", "weud"] },
    };

  protected override string GetFallbackOrientation(string? type) =>
    type switch {
      "bend" => "nw",
      "tjunction" => "uns",
      "xjunction" => "nswe",
      _ => "ns",
    };
}
