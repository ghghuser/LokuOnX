namespace Gokko.Core;

/// <summary>
/// タイル・枠・キューシートの色の番号。0〜7＝用意した8色、-1＝なし、<see cref="CustomBase"/> 以上＝自由に選んだ色（下位24bitが RGB）。
/// </summary>
public static class PadColor
{
    public const int CustomBase = 0x1000000;

    public static bool IsCustom(int color) => color >= CustomBase && color <= (CustomBase | 0xFFFFFF);

    public static int Custom(byte r, byte g, byte b) => CustomBase | (r << 16) | (g << 8) | b;

    public static void Rgb(int color, out byte r, out byte g, out byte b)
    {
        r = (byte)(color >> 16);
        g = (byte)(color >> 8);
        b = (byte)color;
    }

    /// <summary>「#RRGGBB」「RRGGBB」を色の番号へ。</summary>
    public static bool TryParseHex(string? text, out int color)
    {
        color = 0;
        var s = (text ?? "").Normalize(System.Text.NormalizationForm.FormKC).Trim().TrimStart('#');
        if (s.Length != 6 || !int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var v)) return false;
        color = CustomBase | v;
        return true;
    }

    public static string Hex(int color) => "#" + (color & 0xFFFFFF).ToString("X6");
}
