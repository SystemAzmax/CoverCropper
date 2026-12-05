namespace WebDeza.ViewModels;

/// <summary>メニュー［表示］とステータスバーのボタンのズーム（アクティブな子ウィンドウのキャンバスに伝える。設計書 F-03・5.6）</summary>
public enum ZoomAction
{
    /// <summary>表示拡大（中央が中心。1.25 倍）</summary>
    In,

    /// <summary>表示縮小（中央が中心。1 ÷ 1.25 倍）</summary>
    Out,

    /// <summary>全体表示</summary>
    Fit,

    /// <summary>100%（画像の 1 px = 1 物理ピクセル）</summary>
    ActualSize,

    /// <summary>
    /// 指定の倍率（中央が中心。ステータスバーのスライダーと倍率の入力欄。倍率は ZoomRequest.Percent）。
    /// 保存のダイアログのプレビューでは使わない
    /// </summary>
    ToPercent,
}

/// <summary>ズームの依頼（MainViewModel.ZoomRequested）。Percent は ToPercent のときの倍率（%）で、ほかのときは 0</summary>
public readonly record struct ZoomRequest(ZoomAction Action, double Percent = 0)
{
    /// <summary>指定の倍率（%）にする依頼</summary>
    public static ZoomRequest ToPercent(double percent) => new(ZoomAction.ToPercent, percent);
}
