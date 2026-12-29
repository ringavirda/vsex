using ProtoBuf;

namespace IronIndustryExpanded.Networks.Energy.Belts;

/// <summary>Client to server: would the belt in hand strung from the held pulley to the aimed one, open or crossed, be allowed. The cells are world positions of dimension 0.</summary>
[ProtoContract]
internal class BeltAimRequest {
  [ProtoMember(1)]
  public int HeldX;

  [ProtoMember(2)]
  public int HeldY;

  [ProtoMember(3)]
  public int HeldZ;

  [ProtoMember(4)]
  public int AimedX;

  [ProtoMember(5)]
  public int AimedY;

  [ProtoMember(6)]
  public int AimedZ;

  [ProtoMember(7)]
  public bool Crossed;
}

/// <summary>Server to client: the verdict on a <see cref="BeltAimRequest"/>, echoing its key.</summary>
[ProtoContract]
internal class BeltAimAnswer {
  [ProtoMember(1)]
  public int HeldX;

  [ProtoMember(2)]
  public int HeldY;

  [ProtoMember(3)]
  public int HeldZ;

  [ProtoMember(4)]
  public int AimedX;

  [ProtoMember(5)]
  public int AimedY;

  [ProtoMember(6)]
  public int AimedZ;

  [ProtoMember(7)]
  public bool Crossed;

  /// <summary>The refusal code of the click; empty when the belt fits.</summary>
  [ProtoMember(8)]
  public string Code = "";
}
