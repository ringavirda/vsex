using System;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;

namespace IronIndustryExpanded.Networks.Energy.Shafts;

/// <summary>The block-info lines of a shaft segment's last <see cref="MpSegmentReading"/>, shared by every cell that
/// shows one.</summary>
public static class ShaftReadingInfo {
  /// <summary>Appends the torque carried and the rating (N*m) and the strain as per cent of failure.</summary>
  public static void Append(StringBuilder dsc, MpSegmentReading reading) {
    dsc.Lang(
      "iiex:shaft-torque",
      MathF.Round(reading.TorqueNm),
      MathF.Round(reading.RatingNm)
    );
    dsc.Lang("iiex:shaft-strain", MathF.Round(reading.Strain * 100f));
  }
}
