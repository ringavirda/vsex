using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Machining;

/// <summary>Checks machining jobs against the loaded world and fills in what they derive from it.</summary>
public static class MachiningJobs {
  // Cubic metres in one voxel at 16 voxels to the metre.
  private const float CubicMetresPerVoxel = 1f / (16f * 16f * 16f);

  // Units of metal in one voxel (the density rule).
  private const float UnitsPerVoxel = 2.5f;

  /// <summary>Resolves every job in <paramref name="jobs"/> against <paramref name="collectibles"/>, setting
  /// <see cref="MachiningJob.ResolvedMaterial"/> (the job's material, else the input's <c>cuttingMaterial</c>
  /// attribute) and <see cref="MachiningJob.RemovedKg"/>: the job's <c>removed</c>, else (input <c>materialUnits</c>
  /// - count x output <c>materialUnits</c>) / 2.5 units per voxel x 1/4096 m3 per voxel x the material's density.</summary>
  /// <param name="collectibles">The loaded collectibles; null entries are skipped.</param>
  /// <param name="jobs">The jobs to resolve.</param>
  /// <param name="materials">The materials jobs may name; <see cref="CuttingMaterialRegistry.Shared"/> when null.</param>
  /// <returns>One message per job that cannot be resolved: an unknown input, output, fixture, byproduct or material, byproducts of more than one item, no
  /// material where one is needed, no units and no <c>removed</c>, or a removed mass of 0 or less.</returns>
  public static List<string> Resolve(
    IEnumerable<CollectibleObject?> collectibles,
    IEnumerable<MachiningJob> jobs,
    CuttingMaterialRegistry? materials = null
  ) {
    materials ??= CuttingMaterialRegistry.Shared;

    var byCode = new Dictionary<string, CollectibleObject>(
      StringComparer.OrdinalIgnoreCase
    );
    foreach (CollectibleObject? c in collectibles)
      if (c?.Code != null)
        byCode[c.Code.ToString()] = c;

    var errors = new List<string>();
    foreach (MachiningJob job in jobs)
      if (Fill(job, byCode.GetValueOrDefault, materials) is { } fault)
        errors.Add($"{job.Step} '{job.Input}': {fault}");
    return errors;
  }

  // A copy of the cut for the piece `input`, its removed mass and material filled in; null when a stack or the
  // material does not resolve.
  internal static MachiningJob? Resolved(
    MachiningJob cut,
    string input,
    IWorldAccessor world,
    CuttingMaterialRegistry materials
  ) {
    MachiningJob job = cut with { Input = input };
    return Fill(job, Finder(world), materials) is null ? job : null;
  }

  // Why the cut cannot be worked out for the piece `input`; null when it can.
  internal static string? Fault(
    MachiningJob cut,
    string input,
    IWorldAccessor world,
    CuttingMaterialRegistry materials
  ) => Fill(cut with { Input = input }, Finder(world), materials);

  private static System.Func<string, CollectibleObject?> Finder(
    IWorldAccessor world
  ) =>
    code => {
      var location = new AssetLocation(code);
      return (CollectibleObject?)world.GetItem(location)
        ?? world.GetBlock(location);
    };

  // Why the job cannot be resolved, else null with RemovedKg and ResolvedMaterial set.
  private static string? Fill(
    MachiningJob job,
    System.Func<string, CollectibleObject?> find,
    CuttingMaterialRegistry materials
  ) {
    if (find(job.Input) is not { } input) {
      return "no such input item";
    }
    if (find(job.Output) is not { } output) {
      return $"no such output item '{job.Output}'";
    }

    if (job.Fixture is not null && find(job.Fixture) is null) {
      return $"no such fixture item '{job.Fixture}'";
    }
    string? badByproduct = null;
    foreach (MachiningByproduct byproduct in job.Byproducts)
      if (find(byproduct.Code) is null)
        badByproduct ??= $"no such byproduct item '{byproduct.Code}'";
    if (
      badByproduct is null
      && job.Byproducts.Select(b => b.Code)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Count() > 1
    )
      badByproduct =
        "its byproducts name more than one item, and the chips slot holds one";
    if (badByproduct is not null) {
      return badByproduct;
    }

    string? materialCode =
      job.Material
      ?? input.Attributes?[MachiningJob.MaterialAttribute].AsString();
    CuttingMaterial? material = null;
    if (materialCode != null && !materials.TryGet(materialCode, out material)) {
      return $"unknown cutting material '{materialCode}'";
    }
    if (material is null && (job.Removed is null || job.Energy is null)) {
      return "names no cutting material, so its removed mass and energy cannot be derived";
    }

    float removed;
    if (job.Removed is { } declared)
      removed = declared;
    else {
      int inUnits =
        input.Attributes?[MachiningJob.UnitsAttribute].AsInt(0) ?? 0;
      int outUnits =
        output.Attributes?[MachiningJob.UnitsAttribute].AsInt(0) ?? 0;
      if (inUnits <= 0 || outUnits <= 0) {
        return $"input or output carries no '{MachiningJob.UnitsAttribute}' and the job names no 'removed'";
      }
      removed =
        (inUnits - job.Count * outUnits)
        / UnitsPerVoxel
        * CubicMetresPerVoxel
        * material!.Density;
    }
    if (removed <= 0f) {
      return $"removes {removed} kg, which is not above 0";
    }

    job.RemovedKg = removed;
    job.ResolvedMaterial = material?.Code;
    return null;
  }
}
