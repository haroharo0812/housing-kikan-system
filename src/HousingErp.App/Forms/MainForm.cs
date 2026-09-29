namespace HousingErp.App.Forms;

/// <summary>
/// 主画面。
///
/// 左のメニューから機能を選び、右側にその画面を差し替えて表示する。
/// メニューは m_feature とロール別権限から作るため、権限の無い機能は最初から出ない。
/// </summary>
public sealed class MainForm : Form
{
    private readonly AppServices _app = AppServices.Current;
    private readonly TreeView _menu = new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        HideSelection = false,
        ShowLines = false,
        ShowPlusMinus = true,
        ShowRootLines = false,
        ItemHeight = 26,
        Indent = 18,
        Font = Ui.SubHeading,   // 項目幅はこのフォントで測られる。見出しの太字が切れないよう基準を合わせる
    };

    private readonly SplitContainer _split = new()
    {
        Dock = DockStyle.Fill,
        FixedPanel = FixedPanel.Panel1,
        BorderStyle = BorderStyle.None,
    };

    private readonly Panel _content = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly ToolStripStatusLabel _userLabel = new();
    private readonly ToolStripStatusLabel _connectionLabel = new() { Spring = true, TextAlign = ContentAlignment.MiddleRight };

    private readonly Dictionary<string, Form> _opened = new(StringComparer.OrdinalIgnoreCase);

    public MainForm()
    {
        Text = "住宅総合販売基幹システム";
        Font = Ui.Body;
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1100, 700);
        StartPosition = FormStartPosition.CenterScreen;

        var menuHeader = new Label
        {
            Text = "業務メニュー",
            Dock = DockStyle.Top,
            Height = 34,
            Font = Ui.SubHeading,
            ForeColor = Color.White,
            BackColor = Ui.Accent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 0, 0),
        };

        _split.Panel1.Controls.Add(_menu);
        _split.Panel1.Controls.Add(menuHeader);
        _split.Panel1.BackColor = Color.White;
        _split.Panel2.Controls.Add(_content);

        var status = new StatusStrip { SizingGrip = false };
        status.Items.Add(_userLabel);
        status.Items.Add(_connectionLabel);

        Controls.Add(_split);
        Controls.Add(status);
        Controls.Add(BuildMainMenu());

        _menu.AfterSelect += (_, e) =>
        {
            if (e.Node?.Tag is string code) OpenFeature(code);
        };

        Load += (_, _) =>
        {
            BuildMenu();
            // メニューの幅は項目の文字数から決める。画面の拡大率が変わっても切れない
            _split.SplitterDistance = CalcMenuWidth();
            OpenFeature("DASHBOARD");
        };

        var user = _app.Auth.CurrentUser;
        _userLabel.Text = user is null
            ? ""
            : $"{user.UserName} ({user.RoleName}) / {user.DepartmentName}";
        _connectionLabel.Text = $"接続先 : {_app.Settings.DescribeConnection()}";
    }

    /*----------------------------------------------------------------
     * メニュー
     *--------------------------------------------------------------*/

    /// <summary>機能コードと、対応する画面の作り方。</summary>
    private Form CreateForm(string featureCode) => featureCode switch
    {
        "DASHBOARD" => CreateDashboard(),
        "APPROVAL" => new ApprovalForm(),

        // ① 戸建住宅販売
        "LAND" => new LandForm(),
        "SUBDIVISION" => new SubdivisionForm(),
        "LOT" => new LotForm(),
        "LEAD" => new LeadForm(),
        "SALES_CONTRACT" => new SalesContractForm(),
        "CONSTRUCTION" => new ConstructionForm(),
        "BUDGET" => new BudgetForm(),
        "PURCHASE" => new PurchaseOrderForm(),
        "HANDOVER" => new HandoverForm(),

        // ② 大型モール開発
        "DEV_PROJECT" => new DevProjectForm(),
        "DEV_FUNDING" => new DevFundingForm(),
        "MALL" => new MallUnitForm(),
        "TENANT" => new TenantContractForm(),
        "TENANT_SALES" => new TenantSalesForm(),

        // ③ 賃貸
        "BUILDING" => new RentalRoomForm(),
        "RENTAL_APP" => new RentalApplicationForm(),
        "LEASE" => new LeaseForm(),
        "LEASE_BILLING" => new LeaseBillingForm(),
        "TERMINATION" => new TerminationForm(),

        // ④ 高齢者施設
        "FACILITY" => new CareRoomForm(),
        "RESIDENT" => new ResidentForm(),
        "CARE_CONTRACT" => new CareContractForm(),
        "CARE_USAGE" => new CareUsageForm(),
        "CARE_BILLING" => new CareBillingForm(),
        "SHIFT" => new ShiftForm(),

        // ⑤ アフター
        "PROPERTY" => new PropertyForm(),
        "WARRANTY" => new WarrantyForm(),
        "INSPECTION" => new InspectionForm(),
        "DEFECT" => new DefectForm(),
        "REPAIR" => new RepairForm(),

        // 会計・共通
        "INVOICE" => new InvoiceForm(),
        "RECEIPT" => new ReceiptForm(),
        "PAYABLE" => new PayableForm(),
        "JOURNAL" => new JournalForm(),
        "REPORT" => new ReportForm(),

        // マスタ
        "M_PARTNER" => new PartnerForm(),
        "M_ITEM" => new ItemForm(),
        "M_USER" => new UserForm(),
        "M_DEPARTMENT" => new DepartmentForm(),
        "M_ACCOUNT" => new AccountForm(),
        "AUDIT" => new AuditForm(),

        _ => throw new NotSupportedException($"画面が未定義です: {featureCode}"),
    };

    /// <summary>開いている画面を取り出す。自己点検から中身を確かめるために使う。</summary>
    internal Form? OpenedForm(string featureCode) =>
        _opened.TryGetValue(featureCode, out var form) ? form : null;

    /// <summary>ダッシュボードは「やること」からの画面移動を主画面へ伝えてくる。</summary>
    private DashboardForm CreateDashboard()
    {
        var dashboard = new DashboardForm();
        dashboard.NavigateRequested += (_, featureCode) => OpenFeature(featureCode);
        return dashboard;
    }

    /// <summary>
    /// メニューに入っている項目のうち、いちばん長い文字列が収まる幅を求める。
    /// 事業名はデータベースから取るため、固定値だと切れることがある。
    /// </summary>
    private int CalcMenuWidth()
    {
        var widest = 0;
        foreach (TreeNode group in _menu.Nodes)
        {
            widest = Math.Max(widest, TextRenderer.MeasureText(group.Text, Ui.SubHeading).Width);
            foreach (TreeNode child in group.Nodes)
            {
                widest = Math.Max(widest, TextRenderer.MeasureText(child.Text, Ui.Body).Width + _menu.Indent);
            }
        }

        // 展開記号・左右の余白・スクロールバーのぶんを足す
        return Math.Clamp(widest + 56, 220, 460);
    }

    private void BuildMenu()
    {
        _menu.Nodes.Clear();

        var features = _app.Auth.VisibleFeatures;
        var segments = _app.Master.GetSegments().ToDictionary(s => s.SegmentCode);

        void AddGroup(string title, IEnumerable<Feature> items, bool expand = false)
        {
            var list = items.ToList();
            if (list.Count == 0) return;

            var group = new TreeNode(title) { NodeFont = Ui.SubHeading, ForeColor = Ui.Accent };
            foreach (var feature in list)
            {
                group.Nodes.Add(new TreeNode(feature.FeatureName)
                {
                    Tag = feature.FeatureCode,
                    NodeFont = Ui.Body,
                });
            }
            _menu.Nodes.Add(group);
            if (expand) group.Expand();
        }

        AddGroup("ホーム", features.Where(f => f.FeatureCode is "DASHBOARD" or "APPROVAL"), expand: true);

        foreach (var (code, segment) in segments.OrderBy(s => s.Value.SortOrder))
        {
            var label = code switch
            {
                "01" => "① " + segment.SegmentName,
                "02" => "② " + segment.SegmentName,
                "03" => "③ " + segment.SegmentName,
                "04" => "④ " + segment.SegmentName,
                "05" => "⑤ " + segment.SegmentName,
                _ => segment.SegmentName,
            };
            AddGroup(label, features.Where(f => f.SegmentCode == code));
        }

        AddGroup("会計・帳票", features.Where(f =>
            f.SegmentCode is null && f.FeatureCode is "INVOICE" or "RECEIPT" or "PAYABLE" or "JOURNAL" or "REPORT"));

        AddGroup("マスタ管理", features.Where(f =>
            f.SegmentCode is null && f.FeatureCode.StartsWith("M_", StringComparison.Ordinal) || f.FeatureCode == "AUDIT"));
    }

    private MenuStrip BuildMainMenu()
    {
        var menu = new MenuStrip { Dock = DockStyle.Top };

        var file = new ToolStripMenuItem("ファイル(&F)");
        file.DropDownItems.Add("CSV出力先を開く", null, (_, _) =>
        {
            Directory.CreateDirectory(_app.Settings.ExportFolder);
            System.Diagnostics.Process.Start("explorer.exe", _app.Settings.ExportFolder);
        });
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add("終了(&X)", null, (_, _) => Close());

        var tool = new ToolStripMenuItem("ツール(&T)");
        tool.DropDownItems.Add("パスワード変更", null, (_, _) => ChangePassword());
        tool.DropDownItems.Add("接続先の確認", null, (_, _) =>
            Ui.Info(this, $"接続先 : {_app.Settings.DescribeConnection()}\n設定ファイル : {Core.Data.AppSettings.SettingsPath}"));

        var help = new ToolStripMenuItem("ヘルプ(&H)");
        help.DropDownItems.Add("バージョン情報", null, (_, _) => Ui.Info(this,
            "住宅総合販売基幹システム 1.0.0\n\n" +
            "戸建住宅販売 / 大型モール開発 / 賃貸 / 高齢者施設管理 / アフター定期メンテナンス\n" +
            "C# (.NET 10) + Windows Forms + SQL Server"));

        menu.Items.Add(file);
        menu.Items.Add(tool);
        menu.Items.Add(help);
        return menu;
    }

    /*----------------------------------------------------------------
     * 画面の切り替え
     *--------------------------------------------------------------*/

    /// <summary>
    /// 機能を開く。一度開いた画面は保持しておき、次からは読み直すだけにする。
    /// 画面の状態 (絞り込み条件など) が残るので、行ったり来たりしやすい。
    /// </summary>
    public void OpenFeature(string featureCode)
    {
        if (!_app.Auth.CanView(featureCode))
        {
            Ui.Warn(this, "この機能を参照する権限がありません。");
            return;
        }

        try
        {
            Cursor = Cursors.WaitCursor;

            if (!_opened.TryGetValue(featureCode, out var form))
            {
                form = CreateForm(featureCode);
                form.TopLevel = false;
                form.FormBorderStyle = FormBorderStyle.None;
                form.Dock = DockStyle.Fill;
                _opened[featureCode] = form;
                _content.Controls.Add(form);
                _app.Audit.Log("OPEN", featureCode);
            }
            else if (form is ListFormBase list)
            {
                list.SafeReload();
            }

            foreach (Control control in _content.Controls) control.Visible = false;
            form.Visible = true;
            form.Show();
            form.BringToFront();
        }
        catch (Exception ex)
        {
            Ui.ShowError(this, ex);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private void ChangePassword()
    {
        var user = _app.Auth.CurrentUser;
        if (user is null) return;

        var dialog = new EditDialog("パスワード変更", 460);
        var current = dialog.AddText("現在のパスワード", "", 128);
        var next = dialog.AddText("新しいパスワード", "", 128);
        var confirm = dialog.AddText("新しいパスワード (確認)", "", 128);
        current.UseSystemPasswordChar = true;
        next.UseSystemPasswordChar = true;
        confirm.UseSystemPasswordChar = true;
        dialog.Validate(() => next.Text == confirm.Text ? null : "新しいパスワードが一致しません。");

        if (!dialog.Ask(this)) return;

        var (ok, error) = _app.Auth.ChangePassword(user.UserId, current.Text, next.Text);
        if (ok)
        {
            _app.Audit.Log("PASSWORD", detail: "パスワードを変更しました。");
            Ui.Info(this, "パスワードを変更しました。");
        }
        else
        {
            Ui.Warn(this, error ?? "変更できませんでした。");
        }
    }
}
