<#
  機能説明書用の画面撮影 (住宅総合販売基幹システム WinForms 版)
  powershell -ExecutionPolicy Bypass -File shoot.ps1 [-Only CODE,CODE]
  - Release ビルド済みの HousingErp.App.exe を起動し、buchou (管理職) でログインして
    (この環境では admin の初期パスワードが変更済みのため)
    左メニューの各画面と、ボタンで開く入力ダイアログ・確認メッセージを撮る。
  - ダイアログはすべて閉じる (キャンセル) だけで、登録・更新は行わない。
  - パスワードは README.md の初期パスワードを読む。マウス・キー入力は使わず UI オートメーションだけで操作する。
#>
param([string[]]$Only = @())
$ErrorActionPreference = 'Stop'
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -Namespace Shot -Name Native -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool PrintWindow(System.IntPtr h, System.IntPtr hdc, uint f);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool GetWindowRect(System.IntPtr h, out RECT r);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetForegroundWindow(System.IntPtr h);
public struct RECT { public int Left, Top, Right, Bottom; }
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool PostMessage(System.IntPtr h, uint m, System.IntPtr w, System.IntPtr l);
[System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(System.IntPtr h);
[System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(System.IntPtr h, out uint pid);
delegate bool EnumProc(System.IntPtr h, System.IntPtr l);
[System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, System.IntPtr l);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool ScreenToClient(System.IntPtr h, ref POINT p);
public struct POINT { public int X, Y; }
public static void PostClick(System.IntPtr h, int sx, int sy) {
    var p = new POINT { X = sx, Y = sy }; ScreenToClient(h, ref p);
    var l = new System.IntPtr((p.Y << 16) | (p.X & 0xFFFF));
    PostMessage(h, 0x200, System.IntPtr.Zero, l); PostMessage(h, 0x201, new System.IntPtr(1), l); PostMessage(h, 0x202, System.IntPtr.Zero, l);
}
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern System.IntPtr SendMessage(System.IntPtr h, uint m, System.IntPtr w, System.IntPtr l);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern System.IntPtr GetParent(System.IntPtr h);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern int GetDlgCtrlID(System.IntPtr h);
public static void SelectCombo(System.IntPtr combo, int index) {
    SendMessage(combo, 0x14E, new System.IntPtr(index), System.IntPtr.Zero);              // CB_SETCURSEL
    int id = GetDlgCtrlID(combo);
    SendMessage(GetParent(combo), 0x111, new System.IntPtr((1 << 16) | (id & 0xFFFF)), combo); // WM_COMMAND / CBN_SELCHANGE
}
public static long[] Windows(int pid) {
    var list = new System.Collections.Generic.List<long>();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) list.Add(h.ToInt64()); return true; }, System.IntPtr.Zero);
    return list.ToArray();
}
'@
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
$exe = Join-Path $root 'src\HousingErp.App\bin\Release\net10.0-windows\HousingErp.App.exe'
$out = $PSScriptRoot
$pw = ((Get-Content (Join-Path $root 'README.md') -Encoding UTF8) | Select-String 'パスワードはいずれも `([^`]+)`').Matches[0].Groups[1].Value
$AE = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
$CT = [System.Windows.Automation.ControlType]

function Save-Window([IntPtr]$h, [string]$name, [switch]$Screen) {
    $r = New-Object Shot.Native+RECT
    [Shot.Native]::GetWindowRect($h, [ref]$r) | Out-Null
    $w = $r.Right - $r.Left; $hh = $r.Bottom - $r.Top
    if ($w -le 0 -or $hh -le 0) { return }
    $bmp = New-Object System.Drawing.Bitmap($w, $hh)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    if ($Screen) { $g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size) }
    else { $hdc = $g.GetHdc(); [Shot.Native]::PrintWindow($h, $hdc, 2) | Out-Null; $g.ReleaseHdc($hdc) }
    $g.Dispose()
    $path = Join-Path $out ("$name.png")
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    Write-Host "saved: $name"
}
# プロセスの表示中のトップレベルウィンドウ (所有されたダイアログも含む) を Win32 で列挙する
function Handles { return ,([Shot.Native]::Windows($script:proc.Id)) }
function Top-Windows { $a = @(); foreach ($x in (Handles)) { try { $a += $AE::FromHandle([IntPtr]$x) } catch {} }; return $a }
# 実際のマウス・キー入力は使わない (同じデスクトップで他の作業が動いているため)。
# UIA の Invoke はモーダルダイアログが閉じるまで相手の UI オートメーションを止めてしまうので、
# ボタンのあるウィンドウへクリックのメッセージを直接 PostMessage する。
function Click-El($el) {
    $r = $el.Current.BoundingRectangle
    $x = [int]($r.X + $r.Width / 2); $y = [int]($r.Y + $r.Height / 2)
    $hw = $el.Current.NativeWindowHandle
    if ($hw -ne 0 -and $el.Current.ControlType -eq $CT::Button) { [Shot.Native]::PostMessage([IntPtr]$hw, 0xF5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; return }
    $walker = [System.Windows.Automation.TreeWalker]::RawViewWalker
    $cur = $el
    while ($cur -and $cur.Current.NativeWindowHandle -eq 0) { $cur = $walker.GetParent($cur) }
    if (-not $cur) { Write-Host '  no hwnd'; return }
    [Shot.Native]::PostClick([IntPtr]$cur.Current.NativeWindowHandle, $x, $y)
}
function Find-Visible($scope, [string]$name, $type = $null) {
    $cond = New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $name)
    for ($try = 0; $try -lt 6; $try++) {
        try {
            foreach ($e in $scope.FindAll($TS::Descendants, $cond)) {
                if ($e.Current.IsOffscreen) { continue }
                if ($type -and $e.Current.ControlType -ne $type) { continue }
                $r = $e.Current.BoundingRectangle
                if ($r.Width -le 0) { continue }
                return $e
            }
            return $null
        }
        catch { Start-Sleep -Milliseconds 500 }
    }
    return $null
}
function Wait-NewWindow($before, [int]$ms = 7000) {
    $end = [DateTime]::Now.AddMilliseconds($ms)
    while ([DateTime]::Now -lt $end) {
        Start-Sleep -Milliseconds 300
        foreach ($x in (Handles)) { if ($before -notcontains $x) { Start-Sleep -Milliseconds 1800; return $AE::FromHandle([IntPtr]$x) } }
    }
    return $null
}
function Close-Win($w) {
    try { [Shot.Native]::PostMessage([IntPtr]$w.Current.NativeWindowHandle, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null } catch { Write-Host '  close failed' }
    Start-Sleep -Milliseconds 900
}
# ボタンを押し、開いたウィンドウを撮って閉じる。$nested があれば、開いた画面の中のボタンも押して撮る
function Ensure-Clean {
    for ($i = 0; $i -lt 10; $i++) {
        $extra = @(); foreach ($x in (Handles)) { if ($x -ne $script:h.ToInt64()) { $extra += $x } }
        if ($extra.Count -eq 0) { return }
        foreach ($x in $extra) { [Shot.Native]::PostMessage([IntPtr]$x, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
        Start-Sleep -Milliseconds 800
    }
    throw '主画面以外のウィンドウが閉じられないため中止する'
}
function Press($scope, [string]$button, [string]$name, [string]$nested = '') {
    Ensure-Clean
    $el = Find-Visible $scope $button
    if (-not $el) { Write-Host "  not found: $button"; return }
    $before = Handles
    Click-El $el
    $w = Wait-NewWindow $before
    if (-not $w) { Start-Sleep -Milliseconds 800; Save-Window $script:h $name; return }
    $wh = [IntPtr]$w.Current.NativeWindowHandle
    Save-Window $wh $name
    if ($nested) {
        $b2 = Handles
        $el2 = Find-Visible $w $nested
        if ($el2) {
            Click-El $el2
            $w2 = Wait-NewWindow $b2
            if ($w2) { Save-Window ([IntPtr]$w2.Current.NativeWindowHandle) ($name + '_' + $nested); Close-Win $w2 }
        }
    }
    Close-Win $w
    # 閉じた後に確認メッセージ等が続いたら閉じる
    Start-Sleep -Milliseconds 300
    foreach ($x in (Handles)) { if ($x -ne $script:h.ToInt64() -and $before -notcontains $x) { [Shot.Native]::PostMessage([IntPtr]$x, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; Start-Sleep -Milliseconds 700 } }
}
function Select-Combo($scope, [int]$index, [int]$item) {
    $combos = @(); foreach ($c in $scope.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, $CT::ComboBox)))) { if (-not $c.Current.IsOffscreen -and $c.Current.BoundingRectangle.Width -gt 0 -and $c.Current.NativeWindowHandle -ne 0) { $combos += $c } }
    $combos = @($combos | Sort-Object { $_.Current.BoundingRectangle.X })
    if ($combos.Count -le $index) { Write-Host "  combo not found: $index"; return }
    [Shot.Native]::SelectCombo([IntPtr]$combos[$index].Current.NativeWindowHandle, $item)
    Start-Sleep -Milliseconds 2000
}
# メニューを開き、ドロップダウンを主画面の画像に重ねて保存する
function Save-Menu([string]$menu, [string]$name) {
    $mi = Find-Visible $main $menu
    if (-not $mi) { Write-Host "menu not found: $menu"; return }
    $before = Handles
    $mi.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 900
    $drop = $null; foreach ($x in (Handles)) { if ($before -notcontains $x) { $drop = $AE::FromHandle([IntPtr]$x) } }
    $mr = New-Object Shot.Native+RECT; [Shot.Native]::GetWindowRect($script:h, [ref]$mr) | Out-Null
    $bmp = New-Object System.Drawing.Bitmap(($mr.Right - $mr.Left), ($mr.Bottom - $mr.Top))
    $g = [System.Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc(); [Shot.Native]::PrintWindow($script:h, $hdc, 2) | Out-Null; $g.ReleaseHdc($hdc)
    if ($drop) {
        $dh = [IntPtr]$drop.Current.NativeWindowHandle
        $dr = New-Object Shot.Native+RECT; [Shot.Native]::GetWindowRect($dh, [ref]$dr) | Out-Null
        $db = New-Object System.Drawing.Bitmap(($dr.Right - $dr.Left), ($dr.Bottom - $dr.Top))
        $g2 = [System.Drawing.Graphics]::FromImage($db); $hdc2 = $g2.GetHdc(); [Shot.Native]::PrintWindow($dh, $hdc2, 2) | Out-Null; $g2.ReleaseHdc($hdc2); $g2.Dispose()
        $g.DrawImage($db, ($dr.Left - $mr.Left), ($dr.Top - $mr.Top)); $db.Dispose()
    }
    $g.Dispose(); $bmp.Save((Join-Path $out "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    Write-Host "saved: $name"
    return $drop
}
# 画面ごとの撮影内容。a = 押すボタン、sub = 開いた画面の中でさらに押すボタン (n)、t = 切替 (押して撮り、もう一度押して戻す)
$plan = [ordered]@{
    'DASHBOARD'      = @{ m = 'ダッシュボード'; a = @() }
    'APPROVAL'       = @{ m = '承認一覧'; combo = @(@{ i = 0; d = 1; n = '自分が出した申請' }) }
    'LAND'           = @{ m = '用地仕入'; a = @('新規') }
    'SUBDIVISION'    = @{ m = '分譲地'; a = @('新規') }
    'LOT'            = @{ m = '住宅物件 (区画)'; a = @('新規'); t = '採算表示の切替' }
    'LEAD'           = @{ m = '見込客・商談'; a = @('新規', '反響元の分析'); sub = @(@{ b = '商談履歴'; n = '商談を記録' }) }
    'SALES_CONTRACT' = @{ m = '売買契約'; a = @('新規', '引渡し登録', '解約'); sub = @(@{ b = '資金計画'; n = '' }) }
    'CONSTRUCTION'   = @{ m = '工事進捗'; a = @('新規', '原価計上'); sub = @(@{ b = '工程'; n = '実績を入力' }) }
    'BUDGET'         = @{ m = '実行予算'; a = @('新規') }
    'PURCHASE'       = @{ m = '発注'; a = @('新規') }
    'HANDOVER'       = @{ m = '引渡し'; a = @() }
    'DEV_PROJECT'    = @{ m = '開発プロジェクト'; a = @('新規'); sub = @(@{ b = 'フェーズ'; n = '編集' }); t = '投資消化の表示切替' }
    'DEV_FUNDING'    = @{ m = '資金調達'; a = @('新規') }
    'MALL'           = @{ m = 'モール・区画'; a = @('区画の新規', 'モール別の稼働') }
    'TENANT'         = @{ m = 'テナント契約'; a = @('新規', '解約') }
    'TENANT_SALES'   = @{ m = 'テナント売上・歩合賃料'; a = @('売上を報告') }
    'BUILDING'       = @{ m = '賃貸物件・部屋'; a = @('物件の登録', '部屋の新規', '物件別の稼働') }
    'RENTAL_APP'     = @{ m = '入居申込・審査'; a = @('新規', '審査結果を登録', '契約を作成') }
    'LEASE'          = @{ m = '賃貸借契約'; a = @('編集', '契約更新', '解約予告') }
    'LEASE_BILLING'  = @{ m = '月次賃料請求'; a = @() }
    'TERMINATION'    = @{ m = '解約・敷金精算'; a = @('編集', '敷金精算を確定') }
    'FACILITY'       = @{ m = '施設・居室'; a = @('施設の登録', '居室の新規', '施設別の入居率') }
    'RESIDENT'       = @{ m = '入居者'; a = @('新規') }
    'CARE_CONTRACT'  = @{ m = '入居契約'; a = @('新規', '退居') }
    'CARE_USAGE'     = @{ m = '介護サービス利用'; a = @('利用を記録') }
    'CARE_BILLING'   = @{ m = '施設月次請求'; a = @('明細を見る') }
    'SHIFT'          = @{ m = '職員シフト'; a = @('シフトを登録') }
    'PROPERTY'       = @{ m = '引渡し物件台帳'; a = @('編集', '保証を確認') }
    'WARRANTY'       = @{ m = '保証'; a = @() }
    'INSPECTION'     = @{ m = '定期点検'; a = @('日程調整', '点検を実施') }
    'DEFECT'         = @{ m = '不具合受付'; a = @('新規受付', '補修工事を起票') }
    'REPAIR'         = @{ m = '補修工事'; a = @('新規', '完了 (有償なら請求)') }
    'INVOICE'        = @{ m = '請求一覧'; a = @('明細を見る', '入金を登録') }
    'RECEIPT'        = @{ m = '入金・消込'; a = @('入金を登録', '消込内容'); t = '滞納一覧の表示切替' }
    'PAYABLE'        = @{ m = '支払管理'; a = @('支払を登録', '支払履歴') }
    'JOURNAL'        = @{ m = '仕訳'; a = @('仕訳明細', '試算表') }
    'REPORT'         = @{ m = '帳票・分析'; combo = @(@{ i = 0; d = 1; n = '月次売上推移' }, @{ i = 0; d = 2; n = '区画別採算' }, @{ i = 0; d = 3; n = '物件別稼働' }, @{ i = 0; d = 4; n = '施設別入居率' }, @{ i = 0; d = 5; n = '投資消化' }, @{ i = 0; d = 6; n = '滞納一覧' }) }
    'M_PARTNER'      = @{ m = '取引先マスタ'; a = @('新規') }
    'M_ITEM'         = @{ m = '商品マスタ'; a = @('新規') }
    'M_USER'         = @{ m = '利用者マスタ'; a = @() }      # 管理職は編集権限が無く、新規・パスワード初期化は押せない
    'M_DEPARTMENT'   = @{ m = '部門マスタ'; a = @() }      # 同上
    'M_ACCOUNT'      = @{ m = '勘定科目マスタ'; combo = @(@{ i = 0; d = 1; n = '税区分' }) }
    'AUDIT'          = @{ m = '監査ログ'; a = @() }
}
$order = @{}; $k = 0; foreach ($c in $plan.Keys) { $k++; $order[$c] = $k }

$script:proc = Start-Process -FilePath $exe -PassThru
try {
    # ---- ログイン画面 ----
    $login = $null
    for ($i = 0; $i -lt 120 -and -not $login; $i++) { Start-Sleep -Milliseconds 500; foreach ($w in (Top-Windows)) { if ($w.Current.Name -like 'ログイン*') { $login = $w } } }
    if (-not $login) { throw 'ログイン画面が出ない' }
    $lh = [IntPtr]$login.Current.NativeWindowHandle
    Start-Sleep -Milliseconds 1500
    $script:h = $lh
    if ($Only.Count -eq 0) {
        Save-Window $lh 'W00_ログイン'
        Press $login '接続設定' 'W01_接続設定'
    }
    $edits = @(); foreach ($e in $login.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, $CT::Edit)))) { $edits += $e }
    $edits = @($edits | Sort-Object { $_.Current.BoundingRectangle.Y })
    $edits[0].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('buchou')
    $edits[1].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($pw)
    Start-Sleep -Milliseconds 300
    Click-El (Find-Visible $login 'ログイン' $CT::Button)

    $main = $null
    for ($i = 0; $i -lt 120 -and -not $main; $i++) { Start-Sleep -Milliseconds 500; foreach ($w in (Top-Windows)) { if ($w.Current.Name -eq '住宅総合販売基幹システム') { $main = $w } } }
    if (-not $main) { throw 'メイン画面が出ない' }
    $script:h = [IntPtr]$main.Current.NativeWindowHandle
    Start-Sleep -Milliseconds 3000

    # 左メニューの見出しをすべて開く
    $tree = $main.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, $CT::Tree)))
    foreach ($g in $tree.FindAll($TS::Children, (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, $CT::TreeItem)))) {
        try { $g.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() } catch {}
    }
    Start-Sleep -Milliseconds 800

    if ($Only.Count -eq 0) {
        # メニューバー
        foreach ($mn in @(@('ファイル(F)', 'W02_メニュー_ファイル'), @('ツール(T)', 'W03_メニュー_ツール'), @('ヘルプ(H)', 'W04_メニュー_ヘルプ'))) {
            $d = Save-Menu $mn[0] $mn[1]
            $mi = Find-Visible $main $mn[0]
            try { $mi.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch {}
            Start-Sleep -Milliseconds 500
        }
        foreach ($pair in @(@('ツール(T)', 'パスワード変更', 'W05_パスワード変更'), @('ツール(T)', '接続先の確認', 'W06_接続先の確認'), @('ヘルプ(H)', 'バージョン情報', 'W07_バージョン情報'))) {
            $mi = Find-Visible $main $pair[0]
            if (-not $mi) { continue }
            $mi.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 900
            $before = Handles
            $sub = $null
            foreach ($w in (Top-Windows)) { $x = Find-Visible $w $pair[1]; if ($x) { $sub = $x } }
            if ($sub) { Click-El $sub; $w = Wait-NewWindow $before; if ($w) { Save-Window ([IntPtr]$w.Current.NativeWindowHandle) $pair[2]; Close-Win $w } }
            else { Write-Host "submenu not found: $($pair[1])"; try { $mi.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch {} }
        }
    }

    foreach ($code in $plan.Keys) {
        if ($Only.Count -gt 0 -and $Only -notcontains $code) { continue }
        $p = $plan[$code]
        $prefix = '{0:D2}_{1}' -f $order[$code], $code
        Ensure-Clean
        $item = $null
        foreach ($e in $tree.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $p.m)))) { if ($e.Current.ControlType -eq $CT::TreeItem) { $item = $e; break } }
        if ($item) { try { $item.GetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern).ScrollIntoView() } catch {} }
        if (-not $item) {
            Write-Host "menu not found: $($p.m)"
            foreach ($e in $tree.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, $CT::TreeItem)))) { Write-Host ("   {0} off={1} {2}" -f $e.Current.Name, $e.Current.IsOffscreen, $e.Current.BoundingRectangle) }
            continue
        }
        $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Milliseconds 2500
        Save-Window $script:h $prefix
        $n = 0
        foreach ($b in $p.a) { $n++; Press $main $b ('{0}_{1}_{2}' -f $prefix, $n, $b) }
        foreach ($s in $p.sub) { $n++; Press $main $s.b ('{0}_{1}_{2}' -f $prefix, $n, $s.b) $s.n }
        if ($p.t) {
            $n++
            $el = Find-Visible $main $p.t
            if ($el) { Click-El $el; Start-Sleep -Milliseconds 2500; Save-Window $script:h ('{0}_{1}_{2}' -f $prefix, $n, $p.t); Click-El $el; Start-Sleep -Milliseconds 2000 }
        }
        foreach ($c in $p.combo) {
            $n++
            Select-Combo $main $c.i $c.d
            Save-Window $script:h ('{0}_{1}_{2}' -f $prefix, $n, $c.n)
        }
        if ($p.combo) { Select-Combo $main 0 0 }
    }
}
finally {
    Start-Sleep -Milliseconds 500
    if (-not $script:proc.HasExited) {
        try { $script:proc.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 1500 } catch {}
        if (-not $script:proc.HasExited) { $script:proc.Kill() }
    }
}
