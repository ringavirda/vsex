using System;
using System.Globalization;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Industry.Benches;

/// <summary>
/// What a fastener die does to the piece in one stroke, as <c>work.cut</c> of its job holds it: a cut across a
/// section, an upset of a volume, or a thread spread over the whole stroke. Strengths come from the config, the
/// drawn figures from the job.
/// </summary>
/// <param name="Kind"><see cref="CutKind"/>, <see cref="UpsetKind"/> or <see cref="ThreadKind"/>.</param>
/// <param name="WidthVx">Width of the section cut in voxels; a cut only.</param>
/// <param name="DepthVx">Depth cut or upset in voxels, the piece's gauge for a cut and the header's last travel for an
/// upset; not read by a thread.</param>
/// <param name="TravelVx">The drawn travel of the tool at the stock in voxels; not read by a thread.</param>
/// <param name="Ratio">Input-shaft radians per radian of the crank the tool rides; not read by a thread.</param>
/// <param name="VolumeVx3">Volume upset or threaded over the whole job in voxels^3; not read by a cut.</param>
public sealed record BenchCut(
  string Kind,
  float WidthVx,
  float DepthVx,
  float TravelVx,
  float Ratio,
  float VolumeVx3
) {
  /// <summary>A section sheared through: strength x section x depth.</summary>
  public const string CutKind = "cut";

  /// <summary>A head upset: flow stress x volume.</summary>
  public const string UpsetKind = "upset";

  /// <summary>A thread cut cold over the whole stroke: twice the strength x volume.</summary>
  public const string ThreadKind = "thread";

  /// <summary>The <c>work.cut</c> of a cut of <paramref name="widthVx"/> x <paramref name="depthVx"/>.</summary>
  public static object Cut(
    float widthVx,
    float depthVx,
    float travelVx,
    float ratio
  ) =>
    new {
      kind = CutKind,
      widthVx = Exact(widthVx),
      depthVx = Exact(depthVx),
      travelVx = Exact(travelVx),
      ratio = Exact(ratio),
    };

  /// <summary>The <c>work.cut</c> of an upset of <paramref name="volumeVx3"/> over the whole job, the header's last
  /// <paramref name="depthVx"/> of <paramref name="travelVx"/>.</summary>
  public static object Upset(
    float volumeVx3,
    float depthVx,
    float travelVx,
    float ratio
  ) =>
    new {
      kind = UpsetKind,
      volumeVx3 = Exact(volumeVx3),
      depthVx = Exact(depthVx),
      travelVx = Exact(travelVx),
      ratio = Exact(ratio),
    };

  /// <summary>The <c>work.cut</c> of a thread of <paramref name="volumeVx3"/> over the whole job.</summary>
  public static object Thread(float volumeVx3) =>
    new { kind = ThreadKind, volumeVx3 = Exact(volumeVx3) };

  // The decimal figure a float prints as, so the cut reads back as written, not as the float's double.
  private static double Exact(float value) =>
    double.Parse(
      value.ToString("R", CultureInfo.InvariantCulture),
      CultureInfo.InvariantCulture
    );

  /// <summary>Reads a job's cut, or null when it has none or names an unknown kind.</summary>
  public static BenchCut? TryRead(JsonObject? node) {
    if (node is not { Exists: true })
      return null;
    string kind = node["kind"].AsString("");
    if (kind is not (CutKind or UpsetKind or ThreadKind))
      return null;
    return new BenchCut(
      kind,
      node["widthVx"].AsFloat(0f),
      node["depthVx"].AsFloat(0f),
      node["travelVx"].AsFloat(0f),
      node["ratio"].AsFloat(0f),
      node["volumeVx3"].AsFloat(0f)
    );
  }

  /// <summary>The input-shaft angle the cut spans in radians: the whole stroke for a thread.</summary>
  /// <param name="strokeRad">The whole stroke in radians, above zero.</param>
  public float ArcRad(float strokeRad) =>
    Kind == ThreadKind ? strokeRad : StrokeCut.Arc(DepthVx, TravelVx, Ratio);

  /// <summary>Energy (J) of one stroke of the job.</summary>
  /// <param name="strength">Hot cut strength, J per vx^3.</param>
  /// <param name="flowStress">Hot flow stress, J per vx^3.</param>
  /// <param name="heat">The stock's strength over its hot strength, 1 or more.</param>
  /// <param name="strokes">Strokes of the job, at least one.</param>
  public float EnergyJ(
    float strength,
    float flowStress,
    float heat,
    int strokes
  ) =>
    Kind switch {
      CutKind => strength * heat * WidthVx * DepthVx * DepthVx,
      UpsetKind => flowStress * heat * VolumeVx3 / Math.Max(1, strokes),
      ThreadKind => 2f * strength * heat * VolumeVx3 / Math.Max(1, strokes),
      _ => 0f,
    };
}
