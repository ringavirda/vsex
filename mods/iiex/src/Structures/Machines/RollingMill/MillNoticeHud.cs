using Vintagestory.API.Client;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>Draws the notice line at the bottom centre, where the game's error line stands, in a plain light colour. A
/// game error line showing at the same time keeps its place and the notice stands one line above it.</summary>
internal sealed class MillNoticeHud : HudElement {
  private const string LowKey = "low";
  private const string HighKey = "high";
  private const double LineHeight = 32;
  private const double ErrorLineY = -155;
  private const int FadeSteps = 8;

  private static readonly double[] Colour = [0.93, 0.93, 0.9, 1.0];

  private readonly MillNoticeLine _line;
  private readonly CairoFont _font;
  private string _drawn = "";
  private bool _drawnRaised;
  private int _drawnStep = FadeSteps;

  public MillNoticeHud(ICoreClientAPI capi, MillNoticeLine line)
    : base(capi) {
    _line = line;
    ElementBounds dialog = new() {
      Alignment = EnumDialogArea.CenterBottom,
      BothSizing = ElementSizing.Fixed,
      fixedWidth = 600,
      fixedHeight = 5,
    };
    _font = CairoFont
      .WhiteSmallText()
      .WithColor([.. Colour])
      .WithStroke([0.0, 0.0, 0.0, 1.0], 2.0)
      .WithOrientation(EnumTextOrientation.Center);
    SingleComposer = capi
      .Gui.CreateCompo("iiex-millnotice", dialog.FlatCopy())
      .BeginChildElements(dialog)
      .AddDynamicText(
        "",
        _font,
        EnumTextOrientation.Center,
        ElementBounds.Fixed(0, ErrorLineY, 600, 30),
        LowKey
      )
      .AddDynamicText(
        "",
        _font,
        EnumTextOrientation.Center,
        ElementBounds.Fixed(0, ErrorLineY - LineHeight, 600, 30),
        HighKey
      )
      .EndChildElements()
      .Compose();
    TryOpen();
  }

  public override bool Focusable => false;

  public override bool ShouldReceiveKeyboardEvents() => false;

  public override bool TryClose() => false;

  public override void OnRenderGUI(float deltaTime) {
    if (_line.At(capi.InWorldEllapsedMilliseconds) is not { } frame)
      return;
    (string text, float alpha, bool raised) = frame;

    int step = (int)(alpha * FadeSteps + 0.5f);
    if (text != _drawn || raised != _drawnRaised || step != _drawnStep) {
      _drawn = text;
      _drawnRaised = raised;
      _drawnStep = step;
      _font.Color[3] = step / (double)FadeSteps;
      SingleComposer
        .GetDynamicText(LowKey)
        .SetNewText(raised ? "" : text, false, true);
      SingleComposer
        .GetDynamicText(HighKey)
        .SetNewText(raised ? text : "", false, true);
    }
    base.OnRenderGUI(deltaTime);
  }
}
