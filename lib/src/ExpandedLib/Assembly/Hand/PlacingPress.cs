namespace ExpandedLib.Assembling;

/// <summary>One press of the right button. The game repeats a held button's press every build repeat delay and
/// never reports its release, so a press lasts until a frame reads the button up.</summary>
internal sealed class PlacingPress {
  /// <summary>Whether a press has been taken and the button not read up since.</summary>
  public bool Held { get; private set; }

  /// <summary>Takes the press, so its repeats find it held.</summary>
  public void Take() => Held = true;

  /// <summary>Reads the button for a frame: the button up ends the press.</summary>
  /// <param name="down">Whether the right button is down now.</param>
  public void Frame(bool down) {
    if (!down)
      Held = false;
  }

  /// <summary>Ends the press.</summary>
  public void Release() => Held = false;
}
