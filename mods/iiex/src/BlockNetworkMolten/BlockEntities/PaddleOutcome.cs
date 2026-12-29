namespace IronIndustryExpanded.BlockNetworkMolten.BlockEntities;

/// <summary>What a paddle stroke did to a canal cell, see <see cref="BlockEntityMoltenCanal.PushOn"/>.</summary>
public enum PaddleOutcome {
  /// <summary>Metal moved into the next cell.</summary>
  Pushed,

  /// <summary>The struck cell holds no metal.</summary>
  Empty,

  /// <summary>The struck cell has set.</summary>
  Set,

  /// <summary>The canal has no joint toward the face.</summary>
  NoJoint,

  /// <summary>A plate stands at the joint, on either side.</summary>
  Plated,

  /// <summary>The next block is no canal cell and draws its own metal.</summary>
  NoTarget,

  /// <summary>The next cell has set.</summary>
  SetAhead,

  /// <summary>Slag stands in the next cell.</summary>
  SlagAhead,

  /// <summary>Another metal than the pushed one stands in the next cell.</summary>
  MetalAhead,

  /// <summary>The next cell has its bed higher than the struck cell's.</summary>
  Uphill,

  /// <summary>The next cell has no room.</summary>
  FullAhead,
}
