using System;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Industry.Pipes;

/// <summary>The lines a pipe shows of its run, for a machine that is no <see cref="BlockEntityPipe"/> itself: the
/// server reads the run into it, the machine's tree carries it to the clients, and the block info prints it as a pipe
/// does.</summary>
/// <param name="owner">The machine whose block info shows the lines.</param>
public sealed class PipeReadout(BlockEntity owner) {
  /// <summary>The run as last read or received; null before the first read and when no run stood there.</summary>
  public PipeNetworkState? Shown { get; private set; }

  /// <summary>Takes <paramref name="run"/> as the run to show, and marks the machine dirty when a line of it reads
  /// otherwise than before.</summary>
  /// <param name="run">The run's state, copied; null shows an empty pipe.</param>
  public void Read(PipeNetworkState? run) {
    if (run == null ? Shown == null : !Differs(Shown, run))
      return;
    Shown = run == null ? null : Copy(run);
    owner.MarkDirty();
  }

  /// <summary>Writes the shown run to the machine's <paramref name="tree"/>, under <c>pipeReadout</c>.</summary>
  public void ToTree(ITreeAttribute tree) {
    if (Shown is not { } run)
      return;
    ITreeAttribute saved = tree.GetOrAddTreeAttribute(TreeKey);
    saved.SetFloat("vol", run.Volume);
    saved.SetFloat("max", run.MaxVolume);
    saved.SetFloat("temp", run.Temperature);
    saved.SetString("medium", run.MediumType);
    saved.SetInt("openings", run.OpeningsCount);
    saved.SetFloat("flow", run.FlowRate);
    saved.SetFloat("pressure", run.Pressure);
    saved.SetFloat("held", run.HeldPressure);
    saved.SetFloat("passed", run.PassedFlow);
  }

  /// <summary>Reads the shown run from the machine's <paramref name="tree"/>; a tree without one shows an empty
  /// pipe.</summary>
  public void FromTree(ITreeAttribute tree) =>
    Shown = tree.GetTreeAttribute(TreeKey) is { } saved
      ? new PipeNetworkState {
        Volume = saved.GetFloat("vol"),
        MaxVolume = saved.GetFloat("max"),
        Temperature = saved.GetFloat("temp"),
        MediumType = saved.GetString("medium", ""),
        OpeningsCount = saved.GetInt("openings"),
        FlowRate = saved.GetFloat("flow"),
        Pressure = saved.GetFloat("pressure"),
        HeldPressure = saved.GetFloat("held"),
        PassedFlow = saved.GetFloat("passed"),
      }
      : null;

  /// <summary>Appends the shown run's lines to <paramref name="dsc"/>, as <see cref="Append"/> does.</summary>
  public void AppendTo(StringBuilder dsc) => Append(owner, dsc, Shown);

  /// <summary>Appends the readout of <paramref name="run"/>, each line only where the block's <c>infoLines</c> allow
  /// it: the leak while an open run holds air to lose, the medium with its temperature, the pressure, and an
  /// overpressure on a pipe that can burst; one line for an empty run.</summary>
  /// <param name="owner">The block entity whose block info it is.</param>
  /// <param name="dsc">The block info appended to.</param>
  /// <param name="run">The run shown; null reads as an empty one.</param>
  public static void Append(
    BlockEntity owner,
    StringBuilder dsc,
    PipeNetworkState? run
  ) {
    void Info(string key, params object[] args) {
      if (InfoLines.Writes(owner, key))
        dsc.AppendLine(Lang.Get(key, args));
    }

    if (run is { OpeningsCount: > 0, Volume: > 0f })
      Info("exlib:pipe-info-leaking");

    bool liquid = run != null && ExLiquids.Taxonomy.IsLiquid(run.MediumType);
    // Gated on flow rate as well as the medium label.
    if (
      run == null
      || !liquid
        && (
          run.MaxVolume <= 0f
          || run.MediumType.Length == 0 && run.FlowRate <= 0f
        )
    ) {
      Info("exlib:pipe-info-empty");
      return;
    }

    Info(
      "exlib:pipe-info-medium",
      Lang.Get(
        liquid ? "exlib:pipe-medium-water"
        : run.MediumType.Length > 0
          ? "exlib:pipe-medium-" + run.MediumType.ToLowerInvariant()
        : "exlib:pipe-medium-unknown"
      ),
      ExMeasure.Temperature(run.Temperature, "F1")
    );
    if (run.Volume > 0f)
      Info(
        "exlib:pipe-info-pressure",
        ExMeasure.Pressure(ExMeasure.GaugeAtm(run.Pressure))
      );
    if (
      !liquid
      && owner.Block is BlockPipe { CanBurst: true } pipe
      && run.Pressure >= pipe.BurstPressure - 0.001f
    )
      Info("exlib:pipe-info-overpressure");
  }

  /// <summary>Whether <paramref name="now"/> reads otherwise than <paramref name="last"/>, the run last synced; true
  /// with none synced.</summary>
  internal static bool Differs(PipeNetworkState? last, PipeNetworkState now) =>
    last == null
    || Math.Abs(last.Volume - now.Volume) > 0.1f
    || (last.Volume > 0f) != (now.Volume > 0f)
    || Math.Abs(last.Temperature - now.Temperature) > 1f
    || last.MediumType != now.MediumType
    || last.OpeningsCount != now.OpeningsCount
    || Math.Abs(last.FlowRate - now.FlowRate) > 0.05f
    || Math.Abs(last.Pressure - now.Pressure) > 0.02f
    || Math.Abs(last.HeldPressure - now.HeldPressure)
      > PipeNetworkState.PressureStepAtm
    || Math.Abs(last.PassedFlow - now.PassedFlow) > 0.05f;

  internal static PipeNetworkState Copy(PipeNetworkState run) =>
    new() {
      Volume = run.Volume,
      MaxVolume = run.MaxVolume,
      Temperature = run.Temperature,
      MediumType = run.MediumType,
      OpeningsCount = run.OpeningsCount,
      FlowRate = run.FlowRate,
      Pressure = run.Pressure,
      HeldPressure = run.HeldPressure,
      PassedFlow = run.PassedFlow,
    };

  private const string TreeKey = "pipeReadout";
}
