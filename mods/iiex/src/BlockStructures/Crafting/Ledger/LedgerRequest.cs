using ProtoBuf;

namespace IronIndustryExpanded.BlockStructures.Crafting.Ledger;

/// <summary>What a player may ask of a ledger's book.</summary>
public enum LedgerVerb {
  AddHead,
  SetCount,
  Choose,
  SetText,
  ClearDraft,
  Enter,
  Tick,
  Take,
  Release,
  Complete,
  Remove,
  CopyToDraft,
}

/// <summary>Client to server: one change to the book. A verb reads only the fields it names.</summary>
[ProtoContract]
public class LedgerRequest {
  /// <summary>The change asked for.</summary>
  [ProtoMember(1)]
  public LedgerVerb Verb;

  /// <summary>The order, for the verbs that work on one; 0 with <see cref="LedgerVerb.Choose"/> for the
  /// player's draft.</summary>
  [ProtoMember(2)]
  public int Number;

  /// <summary>The product's code for a head line, the line's key for <see cref="LedgerVerb.Tick"/>.</summary>
  [ProtoMember(3)]
  public string Key = "";

  /// <summary>The count of a head line.</summary>
  [ProtoMember(4)]
  public int Count;

  /// <summary>The draft's title, for <see cref="LedgerVerb.SetText"/>.</summary>
  [ProtoMember(5)]
  public string Title = "";

  /// <summary>The draft's note, for <see cref="LedgerVerb.SetText"/>.</summary>
  [ProtoMember(6)]
  public string Note = "";

  /// <summary>What each of <see cref="Takes"/> is chosen for, for <see cref="LedgerVerb.Choose"/>: a code or
  /// a pattern.</summary>
  [ProtoMember(7)]
  public string[] Of = [];

  /// <summary>The way or the item chosen for the code or pattern at the same place of <see cref="Of"/>; empty
  /// for the default.</summary>
  [ProtoMember(8)]
  public string[] Takes = [];
}
