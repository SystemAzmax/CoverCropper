using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace WebDeza.Views.Parameters;

/// <summary>
/// Windows の「色の設定」ダイアログ（comdlg32 の ChooseColor。設計書 5.6）。色のパレットの［その他の色…］で開く。
/// 「作成した色」の 16 色は、アプリを閉じるまで覚えておく（設定には書かない）
/// </summary>
public static class SystemColorDialog
{
    private const int CC_RGBINIT = 0x1;
    private const int CC_FULLOPEN = 0x2;
    private const int CC_ANYCOLOR = 0x100;

    /// <summary>「作成した色」（COLORREF。最初はすべて白）</summary>
    private static readonly int[] CustomColors = Enumerable.Repeat(0x00FFFFFF, 16).ToArray();

    [StructLayout(LayoutKind.Sequential)]
    private struct ChooseColorInfo
    {
        public int StructSize;
        public IntPtr Owner;
        public IntPtr Instance;
        public int Result;
        public IntPtr CustomColors;
        public int Flags;
        public IntPtr CustomData;
        public IntPtr Hook;
        public IntPtr TemplateName;
    }

    [DllImport("comdlg32.dll", EntryPoint = "ChooseColorW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChooseColor(ref ChooseColorInfo info);

    /// <summary>ダイアログを開き、選んだ色（#RRGGBB）を返す。キャンセルしたら null</summary>
    /// <param name="owner">持ち主のウィンドウ（ダイアログはこの上に出る）</param>
    /// <param name="initial">最初に選んでおく色（#RRGGBB）</param>
    public static string? Show(Window? owner, string initial)
    {
        var handle = GCHandle.Alloc(CustomColors, GCHandleType.Pinned);
        try
        {
            var info = new ChooseColorInfo
            {
                StructSize = Marshal.SizeOf<ChooseColorInfo>(),
                Owner = owner is null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle,
                Result = ToColorRef(initial),
                CustomColors = handle.AddrOfPinnedObject(),
                Flags = CC_RGBINIT | CC_FULLOPEN | CC_ANYCOLOR,
            };
            return ChooseColor(ref info) ? FromColorRef(info.Result) : null;
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>#RRGGBB を COLORREF（0x00BBGGRR）にする。読めなければ黒</summary>
    public static int ToColorRef(string color)
    {
        if (color.Length != 7 || color[0] != '#'
            || !int.TryParse(color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            return 0;
        return (rgb & 0xFF) << 16 | (rgb & 0xFF00) | (rgb >> 16 & 0xFF);
    }

    /// <summary>COLORREF（0x00BBGGRR）を #RRGGBB（大文字）にする</summary>
    public static string FromColorRef(int colorRef)
        => $"#{colorRef & 0xFF:X2}{colorRef >> 8 & 0xFF:X2}{colorRef >> 16 & 0xFF:X2}";
}
