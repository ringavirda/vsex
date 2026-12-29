using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.BlockStructures.Engine;

/// <summary>Engine placement geometry resolved from generated attribute accessors.</summary>
public interface IEngineGeometry {
  /// <summary>Gear-housing cell offset (the block's <c>gearHousingOffset</c> node), or null.</summary>
  JsonObject? GearHousingOffset { get; }
}
