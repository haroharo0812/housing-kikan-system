namespace HousingErp.App.Forms;

/*====================================================================
 * ② 大型モール開発事業の画面
 *==================================================================*/

/// <summary>開発プロジェクト。投資決裁とフェーズ管理。</summary>
public sealed class DevProjectForm : ListFormBase
{
    private readonly ComboBox _status;
    private bool _costMode;

    public DevProjectForm() : base("DEV_PROJECT", "開発プロジェクト")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("フェーズ", (_, _) => ShowPhases(), requireEdit: true);
        AddButton("投資決裁を申請", (_, _) => Submit(), requireEdit: true);
        AddButton("投資消化の表示切替", (_, _) => ToggleCost());
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.DevStatuses));
        BuildProjectColumns();
    }

    private void BuildProjectColumns()
    {
        Grid.Columns.Clear();
        AddColumn("プロジェクト番号", nameof(DevProject.ProjectNo), 140);
        AddColumn("プロジェクト名", nameof(DevProject.ProjectName), 280);
        AddColumn("都道府県", nameof(DevProject.Prefecture), 90);
        AddColumn("敷地(m2)", nameof(DevProject.SiteArea), 100, "#,##0.00", alignRight: true);
        AddColumn("延床(m2)", nameof(DevProject.TotalFloorArea), 100, "#,##0.00", alignRight: true);
        AddColumn("賃貸可能(m2)", nameof(DevProject.LeasableArea), 110, "#,##0.00", alignRight: true);
        AddMoneyColumn("総投資額", nameof(DevProject.TotalInvestment), 140);
        AddMoneyColumn("実際原価", nameof(DevProject.ActualCost), 140);
        AddColumn("消化率(%)", nameof(DevProject.CostRate), 80, "#,##0.0", alignRight: true);
        AddMoneyColumn("目標NOI", nameof(DevProject.TargetNoi), 130);
        AddColumn("利回り(%)", nameof(DevProject.TargetYield), 80, "#,##0.00", alignRight: true);
        AddDateColumn("開業予定", nameof(DevProject.PlannedOpenDate));
        AddColumn("状態", nameof(DevProject.StatusName), 100);
        AddColumn("責任者", nameof(DevProject.ManagerUserName), 100);
    }

    private void BuildCostColumns()
    {
        Grid.Columns.Clear();
        AddColumn("プロジェクト番号", nameof(DevProjectCost.ProjectNo), 140);
        AddColumn("プロジェクト名", nameof(DevProjectCost.ProjectName), 280);
        AddColumn("状態", nameof(DevProjectCost.StatusName), 100);
        AddMoneyColumn("総投資額", nameof(DevProjectCost.TotalInvestment), 140);
        AddMoneyColumn("実際原価", nameof(DevProjectCost.ActualCost), 140);
        AddMoneyColumn("残予算", nameof(DevProjectCost.RemainingBudget), 140);
        AddColumn("消化率(%)", nameof(DevProjectCost.CostRate), 80, "#,##0.0", alignRight: true);
        AddMoneyColumn("調達額", nameof(DevProjectCost.FundingAmount), 140);
        AddColumn("テナント数", nameof(DevProjectCost.TenantCount), 90, alignRight: true);
        AddMoneyColumn("月額賃料", nameof(DevProjectCost.MonthlyRent), 130);
        AddMoneyColumn("年換算賃料", nameof(DevProjectCost.AnnualRent), 140);
        AddMoneyColumn("目標NOI", nameof(DevProjectCost.TargetNoi), 130);
    }

    private void ToggleCost()
    {
        _costMode = !_costMode;
        if (_costMode) BuildCostColumns(); else BuildProjectColumns();
        SafeReload();
    }

    protected override void LoadData()
    {
        if (_costMode)
        {
            Bind(App.Development.GetProjectCosts(), "投資の消化状況とテナント賃料の対比");
            return;
        }

        var rows = App.Development.GetProjects(Value(_status));
        Bind(rows, $"総投資額 {rows.Sum(r => r.TotalInvestment):N0} 円");
    }

    protected override void OnNew() => Edit(new DevProject
    {
        Status = "PLAN",
        PlannedOpenDate = DateTime.Today.AddYears(3),
        ManagerUserId = App.UserId,
    });

    protected override void OnEditSelected()
    {
        if (_costMode)
        {
            var row = RequireSelection<DevProjectCost>();
            if (row is null) return;
            var target = App.Development.GetProject(row.DevProjectId);
            if (target is not null) Edit(target);
            return;
        }

        var project = RequireSelection<DevProject>();
        if (project is not null) Edit(project);
    }

    private void Edit(DevProject p)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(p.DevProjectId == 0 ? "開発プロジェクトの登録" : $"開発プロジェクトの編集 ({p.ProjectNo})", 620);
        var name = dialog.AddText("プロジェクト名", p.ProjectName, 100, required: true);
        var pref = dialog.AddText("都道府県", p.Prefecture, 10);
        var address = dialog.AddText("所在地", p.Address);
        dialog.AddHeading("規模");
        var site = dialog.AddNumber("敷地面積 (m2)", p.SiteArea, 2);
        var floor = dialog.AddNumber("延床面積 (m2)", p.TotalFloorArea, 2);
        var leasable = dialog.AddNumber("賃貸可能面積 (m2)", p.LeasableArea, 2);
        dialog.AddHeading("投資計画");
        var investment = dialog.AddNumber("総投資額", p.TotalInvestment);
        var noi = dialog.AddNumber("年間目標NOI", p.TargetNoi);
        dialog.AddHeading("日程・体制");
        var plannedOpen = dialog.AddDate("開業予定日", p.PlannedOpenDate, allowEmpty: true);
        var actualOpen = dialog.AddDate("開業実績日", p.ActualOpenDate, allowEmpty: true);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.DevStatuses, null), p.Status);
        var manager = dialog.AddPicker("責任者", App.Master.GetUsers(true), u => u.UserId, p.ManagerUserId);
        var dept = dialog.AddPicker("担当部門", App.Master.GetDepartments(), d => d.DepartmentId, p.DepartmentId);
        var remarks = dialog.AddMemo("備考", p.Remarks);

        if (!dialog.Ask(this)) return;

        p.ProjectName = name.Text.Trim();
        p.Prefecture = EditDialog.TextOf(pref);
        p.Address = EditDialog.TextOf(address);
        p.SiteArea = site.Value;
        p.TotalFloorArea = floor.Value;
        p.LeasableArea = leasable.Value;
        p.TotalInvestment = investment.Value;
        p.TargetNoi = noi.Value;
        p.PlannedOpenDate = EditDialog.DateOf(plannedOpen);
        p.ActualOpenDate = EditDialog.DateOf(actualOpen);
        p.Status = EditDialog.CodeOf(status);
        p.ManagerUserId = EditDialog.IdOf<User>(manager, u => u.UserId);
        p.DepartmentId = EditDialog.IdOf<Department>(dept, d => d.DepartmentId);
        p.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Development.SaveProject(p, App.UserId);
            App.Audit.Log(p.DevProjectId == 0 ? "CREATE" : "UPDATE", FeatureCode, "DEVELOP", id, p.ProjectName);
            SetStatus($"目標NOI利回り {p.TargetYield:0.00}% で保存しました。");
        });
    }

    private void ShowPhases()
    {
        var project = _costMode
            ? App.Development.GetProject(RequireSelection<DevProjectCost>()?.DevProjectId ?? 0)
            : RequireSelection<DevProject>();
        if (project is null) return;

        new DevPhaseDialog(project.DevProjectId).ShowDialog(this);
        SafeReload();
    }

    private void Submit()
    {
        var project = RequireSelection<DevProject>();
        if (project is null || !RequireEdit()) return;

        if (project.Status is not ("PLAN" or "PENDING"))
        {
            Ui.Warn(this, "構想中のプロジェクトだけが申請できます。");
            return;
        }

        var route = App.Approval.GetRoute("DEVELOP", "02", project.TotalInvestment);
        var steps = route.Count == 0 ? "(承認ルート未設定)" : string.Join(" → ", route.Select(r => r.StepName));

        if (!Ui.Confirm(this,
            $"{project.ProjectName}\n総投資額 {project.TotalInvestment:N0} 円 / 目標NOI利回り {project.TargetYield:0.00}%\n\n" +
            $"承認ルート : {steps}\n\n投資決裁を申請しますか?"))
            return;

        Run(() =>
        {
            App.Development.SubmitProject(project.DevProjectId, App.UserId);
            App.Audit.Log("SUBMIT", FeatureCode, "DEVELOP", project.DevProjectId, project.ProjectNo);
        }, $"{project.ProjectNo} の投資決裁を申請しました。");
    }
}

/// <summary>プロジェクト 1 件のフェーズ。</summary>
public sealed class DevPhaseDialog : Form
{
    private readonly AppServices _app = AppServices.Current;
    private readonly int _projectId;
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AutoGenerateColumns = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, RowHeadersVisible = false,
        BackgroundColor = Color.White,
    };
    private readonly Label _summary = new() { Dock = DockStyle.Bottom, Height = 28, Padding = new Padding(8, 6, 0, 0) };

    public DevPhaseDialog(int projectId)
    {
        _projectId = projectId;
        var project = _app.Development.GetProject(projectId);

        Text = $"開発フェーズ - {project?.ProjectName}";
        Font = Ui.Body;
        ClientSize = new Size(960, 440);
        StartPosition = FormStartPosition.CenterParent;

        void Add(string header, string prop, int width, string? format = null, bool right = false)
        {
            var column = new DataGridViewTextBoxColumn { HeaderText = header, DataPropertyName = prop, Width = width };
            if (format is not null) column.DefaultCellStyle.Format = format;
            if (right) column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _grid.Columns.Add(column);
        }

        Add("順", nameof(DevPhase.StepNo), 45, right: true);
        Add("フェーズ", nameof(DevPhase.PhaseName), 170);
        Add("開始予定", nameof(DevPhase.PlannedStart), 95, "yyyy/MM/dd");
        Add("完了予定", nameof(DevPhase.PlannedEnd), 95, "yyyy/MM/dd");
        Add("開始実績", nameof(DevPhase.ActualStart), 95, "yyyy/MM/dd");
        Add("完了実績", nameof(DevPhase.ActualEnd), 95, "yyyy/MM/dd");
        Add("予算", nameof(DevPhase.BudgetAmount), 130, "#,##0", right: true);
        Add("実績", nameof(DevPhase.ActualAmount), 130, "#,##0", right: true);
        Add("進捗(%)", nameof(DevPhase.ProgressRate), 70, "#,##0.0", right: true);
        Add("状態", nameof(DevPhase.Status), 70);

        var toolbar = new ToolStrip { Dock = DockStyle.Top, RenderMode = ToolStripRenderMode.System };
        void Button(string text, Action action)
        {
            var button = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text };
            button.Click += (_, _) =>
            {
                try { action(); Reload(); }
                catch (Exception ex) { Ui.ShowError(this, ex); }
            };
            toolbar.Items.Add(button);
        }

        Button("標準フェーズを作成", () =>
        {
            if (_app.Development.CreateStandardPhases(_projectId) == 0)
                Ui.Info(this, "既にフェーズが登録されています。");
        });
        Button("編集", EditSelected);

        Controls.Add(_grid);
        Controls.Add(_summary);
        Controls.Add(toolbar);
        Load += (_, _) => Reload();
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) { EditSelected(); Reload(); } };
    }

    private void Reload()
    {
        var rows = _app.Development.GetPhases(_projectId);
        _grid.DataSource = rows;
        _summary.Text = $"予算合計 {rows.Sum(r => r.BudgetAmount):N0} 円 / 実績合計 {rows.Sum(r => r.ActualAmount):N0} 円";
    }

    private void EditSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem is not DevPhase phase)
        {
            Ui.Warn(this, "フェーズを選んでください。");
            return;
        }

        var dialog = new EditDialog($"フェーズの編集 - {phase.PhaseName}", 520);
        var name = dialog.AddText("フェーズ名", phase.PhaseName, 40, required: true);
        var plannedStart = dialog.AddDate("開始予定日", phase.PlannedStart, allowEmpty: true);
        var plannedEnd = dialog.AddDate("完了予定日", phase.PlannedEnd, allowEmpty: true);
        var actualStart = dialog.AddDate("開始実績日", phase.ActualStart, allowEmpty: true);
        var actualEnd = dialog.AddDate("完了実績日", phase.ActualEnd, allowEmpty: true);
        var budget = dialog.AddNumber("予算", phase.BudgetAmount);
        var actual = dialog.AddNumber("実績", phase.ActualAmount);
        var rate = dialog.AddNumber("進捗率 (%)", phase.ProgressRate, 1, 100);
        var status = dialog.AddCombo("状態", new List<Ui.Choice>
        {
            new("PLAN", "予定"), new("WORKING", "進行中"), new("DONE", "完了"),
        }, phase.Status);
        var note = dialog.AddMemo("メモ", phase.Note, 60);

        if (!dialog.Ask(this)) return;

        phase.PhaseName = name.Text.Trim();
        phase.PlannedStart = EditDialog.DateOf(plannedStart);
        phase.PlannedEnd = EditDialog.DateOf(plannedEnd);
        phase.ActualStart = EditDialog.DateOf(actualStart);
        phase.ActualEnd = EditDialog.DateOf(actualEnd);
        phase.BudgetAmount = budget.Value;
        phase.ActualAmount = actual.Value;
        phase.ProgressRate = rate.Value;
        phase.Status = EditDialog.CodeOf(status);
        phase.Note = EditDialog.TextOf(note);

        _app.Development.SavePhase(phase);
    }
}

/// <summary>資金調達。借入・出資・自己資金の内訳と返済額の目安。</summary>
public sealed class DevFundingForm : ListFormBase
{
    private readonly ComboBox _project;

    public DevFundingForm() : base("DEV_FUNDING", "資金調達")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddStandardButtons();

        var projects = new List<Ui.Choice> { new("", "(すべて)") };
        projects.AddRange(App.Development.GetProjects()
            .Select(p => new Ui.Choice(p.DevProjectId.ToString(), p.ProjectName)));
        _project = AddFilterCombo("プロジェクト", projects, 260);

        AddColumn("プロジェクト", nameof(DevFunding.ProjectName), 280);
        AddColumn("調達区分", nameof(DevFunding.FundingTypeName), 100);
        AddColumn("相手先", nameof(DevFunding.PartnerName), 200);
        AddMoneyColumn("調達額", nameof(DevFunding.Amount), 150);
        AddColumn("金利(%)", nameof(DevFunding.InterestRate), 80, "0.0000", alignRight: true);
        AddDateColumn("実行日", nameof(DevFunding.ExecuteDate));
        AddDateColumn("返済開始", nameof(DevFunding.RepayStartDate));
        AddColumn("返済期間(月)", nameof(DevFunding.RepayMonths), 100, alignRight: true);
        AddMoneyColumn("月次返済額", nameof(DevFunding.MonthlyRepayment), 130);
        AddColumn("状態", nameof(DevFunding.Status), 80);
    }

    protected override void LoadData()
    {
        int? projectId = int.TryParse(Value(_project), out var id) ? id : null;
        var rows = App.Development.GetFundings(projectId);
        Bind(rows, $"調達額合計 {rows.Sum(r => r.Amount):N0} 円 / 月次返済 {rows.Sum(r => r.MonthlyRepayment):N0} 円");
    }

    protected override void OnNew() => Edit(new DevFunding { FundingType = "LOAN", Status = "PLAN", RepayMonths = 240 });

    protected override void OnEditSelected()
    {
        var funding = RequireSelection<DevFunding>();
        if (funding is not null) Edit(funding);
    }

    private void Edit(DevFunding f)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(f.FundingId == 0 ? "資金調達の登録" : "資金調達の編集", 560);
        var project = dialog.AddPicker("プロジェクト", App.Development.GetProjects(), p => p.DevProjectId,
                                       f.DevProjectId == 0 ? null : f.DevProjectId, allowEmpty: false);
        var type = dialog.AddCombo("調達区分", Ui.Choices(Codes.FundingTypes, null), f.FundingType);
        var partner = dialog.AddPicker("相手先", App.Master.GetPartners("BANK"), p => p.PartnerId, f.PartnerId);
        var amount = dialog.AddNumber("調達額", f.Amount);
        var rate = dialog.AddNumber("金利 (年利 例:0.0125)", f.InterestRate, 4, 1m);
        var execute = dialog.AddDate("実行日", f.ExecuteDate, allowEmpty: true);
        var repayStart = dialog.AddDate("返済開始日", f.RepayStartDate, allowEmpty: true);
        var months = dialog.AddNumber("返済期間 (月)", f.RepayMonths, 0, 600);
        var status = dialog.AddCombo("状態", new List<Ui.Choice>
        {
            new("PLAN", "計画"), new("EXECUTED", "実行済"), new("REPAID", "返済完了"),
        }, f.Status);
        var note = dialog.AddMemo("備考", f.Note, 60);

        dialog.Validate(() => project.SelectedItem is DevProject ? null : "プロジェクトを選んでください。");

        if (!dialog.Ask(this)) return;

        f.DevProjectId = EditDialog.IdOf<DevProject>(project, p => p.DevProjectId) ?? 0;
        f.FundingType = EditDialog.CodeOf(type);
        f.PartnerId = EditDialog.IdOf<Partner>(partner, p => p.PartnerId);
        f.Amount = amount.Value;
        f.InterestRate = rate.Value;
        f.ExecuteDate = EditDialog.DateOf(execute);
        f.RepayStartDate = EditDialog.DateOf(repayStart);
        f.RepayMonths = (int)months.Value;
        f.Status = EditDialog.CodeOf(status);
        f.Note = EditDialog.TextOf(note);

        Run(() =>
        {
            App.Development.SaveFunding(f);
            App.Audit.Log(f.FundingId == 0 ? "CREATE" : "UPDATE", FeatureCode, "FUNDING", f.FundingId, f.FundingTypeName);
            SetStatus($"月次返済額の目安 {f.MonthlyRepayment:N0} 円");
        });
    }
}

/// <summary>モールと区画。空き区画の把握とリーシングの起点。</summary>
public sealed class MallUnitForm : ListFormBase
{
    private readonly ComboBox _mall;
    private readonly ComboBox _status;

    public MallUnitForm() : base("MALL", "モール・区画")
    {
        AddButton("区画の新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("区画の編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("モール別の稼働", (_, _) => ShowMallSummary());
        AddStandardButtons();

        var malls = new List<Ui.Choice> { new("", "(すべて)") };
        malls.AddRange(App.Development.GetMalls().Select(m => new Ui.Choice(m.MallId.ToString(), m.MallName)));
        _mall = AddFilterCombo("モール", malls, 220);
        _status = AddFilterCombo("状態", Ui.Choices(Codes.UnitStatuses));

        AddColumn("モール", nameof(MallUnit.MallName), 200);
        AddColumn("区画コード", nameof(MallUnit.UnitCode), 100);
        AddColumn("区画名", nameof(MallUnit.UnitName), 200);
        AddColumn("階", nameof(MallUnit.FloorNo), 50);
        AddColumn("面積(m2)", nameof(MallUnit.Area), 90, "#,##0.00", alignRight: true);
        AddColumn("業種", nameof(MallUnit.CategoryName), 100);
        AddMoneyColumn("坪単価/m2", nameof(MallUnit.BaseRentPerSqm), 100);
        AddMoneyColumn("標準賃料", nameof(MallUnit.StandardRent), 130);
        AddColumn("状態", nameof(MallUnit.StatusName), 100);
        AddColumn("入居テナント", nameof(MallUnit.ShopName), 240);
    }

    protected override void LoadData()
    {
        int? mallId = int.TryParse(Value(_mall), out var id) ? id : null;
        var rows = App.Development.GetUnits(mallId, Value(_status));
        var occupied = rows.Count(r => r.Status == "OCCUPIED");
        var rate = rows.Count == 0 ? 0 : 100m * occupied / rows.Count;
        Bind(rows, $"入居 {occupied} / {rows.Count} 区画 (稼働率 {rate:0.0}%)");
    }

    protected override void AfterBind() => HighlightRows<MallUnit>(u => u.Status == "VACANT");

    protected override void OnNew() => Edit(new MallUnit { Status = "VACANT" });

    protected override void OnEditSelected()
    {
        var unit = RequireSelection<MallUnit>();
        if (unit is not null) Edit(unit);
    }

    private void Edit(MallUnit u)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(u.UnitId == 0 ? "区画の登録" : $"区画の編集 ({u.UnitCode})", 520);
        var mall = dialog.AddPicker("モール", App.Development.GetMalls(), m => m.MallId,
                                    u.MallId == 0 ? null : u.MallId, allowEmpty: false);
        var code = dialog.AddText("区画コード", u.UnitCode, 16, required: true);
        var name = dialog.AddText("区画名", u.UnitName, 60, required: true);
        var floor = dialog.AddText("階", u.FloorNo, 6);
        var area = dialog.AddNumber("面積 (m2)", u.Area, 2);
        var category = dialog.AddText("業種", u.CategoryName, 40);
        var rent = dialog.AddNumber("m2 単価 (月額)", u.BaseRentPerSqm);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.UnitStatuses, null), u.Status);

        dialog.Validate(() => mall.SelectedItem is Mall ? null : "モールを選んでください。");

        if (!dialog.Ask(this)) return;

        u.MallId = EditDialog.IdOf<Mall>(mall, m => m.MallId) ?? 0;
        u.UnitCode = code.Text.Trim();
        u.UnitName = name.Text.Trim();
        u.FloorNo = EditDialog.TextOf(floor);
        u.Area = area.Value;
        u.CategoryName = EditDialog.TextOf(category);
        u.BaseRentPerSqm = rent.Value;
        u.Status = EditDialog.CodeOf(status);

        Run(() =>
        {
            var id = App.Development.SaveUnit(u);
            App.Audit.Log(u.UnitId == 0 ? "CREATE" : "UPDATE", FeatureCode, "UNIT", id, u.UnitName);
        }, "区画を保存しました。");
    }

    private void ShowMallSummary()
    {
        var malls = App.Development.GetMalls();
        var text = string.Join("\n", malls.Select(m =>
            $"{m.MallName}\n  区画 {m.UnitCount} / 入居 {m.OccupiedCount} (稼働率 {m.OccupancyRate:0.0}%)\n" +
            $"  月額賃料 {m.MonthlyRent:N0} 円 / 賃貸可能面積 {m.LeasableArea:N0} m2"));
        Ui.Info(this, $"モール別の稼働状況\n\n{text}");
    }
}

/// <summary>テナント契約。固定賃料と歩合賃料の条件を持つ。</summary>
public sealed class TenantContractForm : ListFormBase
{
    private readonly ComboBox _status;
    private readonly TextBox _keyword;

    public TenantContractForm() : base("TENANT", "テナント契約")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("承認申請", (_, _) => Submit(), requireEdit: true);
        AddButton("開業日到来分を契約中へ", (_, _) => ActivateStarted(), requireEdit: true);
        AddButton("解約", (_, _) => Terminate(), requireEdit: true);
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.TenantStatuses));
        _keyword = AddFilterText("店舗・テナント名");

        AddColumn("契約番号", nameof(TenantContract.ContractNo), 120);
        AddColumn("モール", nameof(TenantContract.MallName), 180);
        AddColumn("区画", nameof(TenantContract.UnitCode), 80);
        AddColumn("面積(m2)", nameof(TenantContract.UnitArea), 90, "#,##0.00", alignRight: true);
        AddColumn("店舗名", nameof(TenantContract.ShopName), 240);
        AddColumn("テナント", nameof(TenantContract.PartnerName), 200);
        AddDateColumn("開始日", nameof(TenantContract.StartDate));
        AddDateColumn("終了日", nameof(TenantContract.EndDate));
        AddMoneyColumn("固定賃料", nameof(TenantContract.BaseRent), 120);
        AddMoneyColumn("共益費", nameof(TenantContract.CommonFee));
        AddColumn("歩合率(%)", nameof(TenantContract.SalesRatePct), 85, "#,##0.0", alignRight: true);
        AddMoneyColumn("最低保証", nameof(TenantContract.MinGuaranteeRent), 120);
        AddMoneyColumn("保証金", nameof(TenantContract.DepositAmount), 130);
        AddColumn("状態", nameof(TenantContract.StatusName), 90);
    }

    protected override void LoadData()
    {
        var rows = App.Development.GetTenantContracts(null, Value(_status), Value(_keyword));
        Bind(rows, $"月額賃料合計 {rows.Where(r => r.Status == "ACTIVE").Sum(r => r.MonthlyTotal):N0} 円");
    }

    protected override void OnNew() => Edit(new TenantContract
    {
        ContractDate = DateTime.Today,
        StartDate = DateTime.Today,
        EndDate = DateTime.Today.AddYears(5),
        Status = "DRAFT",
    });

    protected override void OnEditSelected()
    {
        var contract = RequireSelection<TenantContract>();
        if (contract is not null) Edit(contract);
    }

    private void Edit(TenantContract c)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(c.TenantContractId == 0 ? "テナント契約の登録" : $"テナント契約の編集 ({c.ContractNo})", 600);
        var unit = dialog.AddPicker("区画", App.Development.GetUnits(), u => u.UnitId,
                                    c.UnitId == 0 ? null : c.UnitId, allowEmpty: false);
        var partner = dialog.AddPicker("テナント", App.Master.GetPartners("TENANT"), p => p.PartnerId,
                                       c.PartnerId == 0 ? null : c.PartnerId, allowEmpty: false);
        var shop = dialog.AddText("店舗名", c.ShopName, 100, required: true);
        dialog.AddHeading("契約期間");
        var contractDate = dialog.AddDate("契約日", c.ContractDate);
        var start = dialog.AddDate("開始日", c.StartDate);
        var end = dialog.AddDate("終了日", c.EndDate, allowEmpty: true);
        var open = dialog.AddDate("開店日", c.OpenDate, allowEmpty: true);
        dialog.AddHeading("賃料条件");
        var baseRent = dialog.AddNumber("固定賃料 (月額)", c.BaseRent);
        var commonFee = dialog.AddNumber("共益費 (月額)", c.CommonFee);
        var rate = dialog.AddNumber("歩合率 (%)", c.SalesRatePct, 3, 100);
        var guarantee = dialog.AddNumber("最低保証賃料", c.MinGuaranteeRent);
        var deposit = dialog.AddNumber("保証金", c.DepositAmount);
        var keyMoney = dialog.AddNumber("礼金", c.KeyMoney);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.TenantStatuses, null), c.Status);
        var remarks = dialog.AddMemo("備考", c.Remarks);

        dialog.Validate(() => unit.SelectedItem is MallUnit ? null : "区画を選んでください。");
        dialog.Validate(() => partner.SelectedItem is Partner ? null : "テナントを選んでください。");

        if (!dialog.Ask(this)) return;

        c.UnitId = EditDialog.IdOf<MallUnit>(unit, u => u.UnitId) ?? 0;
        c.PartnerId = EditDialog.IdOf<Partner>(partner, p => p.PartnerId) ?? 0;
        c.ShopName = shop.Text.Trim();
        c.ContractDate = contractDate.Value.Date;
        c.StartDate = start.Value.Date;
        c.EndDate = EditDialog.DateOf(end);
        c.OpenDate = EditDialog.DateOf(open);
        c.BaseRent = baseRent.Value;
        c.CommonFee = commonFee.Value;
        c.SalesRatePct = rate.Value;
        c.MinGuaranteeRent = guarantee.Value;
        c.DepositAmount = deposit.Value;
        c.KeyMoney = keyMoney.Value;
        c.Status = EditDialog.CodeOf(status);
        c.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Development.SaveTenantContract(c, App.UserId);
            App.Audit.Log(c.TenantContractId == 0 ? "CREATE" : "UPDATE", FeatureCode, "TENANT", id, c.ShopName);
        }, "テナント契約を保存しました。");
    }

    private void Submit()
    {
        var c = RequireSelection<TenantContract>();
        if (c is null || !RequireEdit()) return;

        if (c.Status is not ("DRAFT" or "PENDING"))
        {
            Ui.Warn(this, "作成中の契約だけが申請できます。");
            return;
        }

        if (!Ui.Confirm(this, $"{c.ShopName} (月額 {c.MonthlyTotal:N0} 円) を申請します。")) return;

        Run(() =>
        {
            App.Development.SubmitTenantContract(c.TenantContractId, App.UserId);
            App.Audit.Log("SUBMIT", FeatureCode, "TENANT", c.TenantContractId, c.ContractNo);
        }, $"{c.ContractNo} を申請しました。");
    }

    private void ActivateStarted()
    {
        if (!RequireEdit()) return;
        Run(() =>
        {
            var count = App.Development.ActivateStartedContracts();
            SetStatus($"{count} 件を契約中にしました。");
        });
    }

    private void Terminate()
    {
        var c = RequireSelection<TenantContract>();
        if (c is null || !RequireEdit()) return;

        var dialog = new EditDialog($"テナントの解約 ({c.ShopName})", 480);
        var date = dialog.AddDate("解約日", DateTime.Today);
        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            App.Development.TerminateTenantContract(c.TenantContractId, date.Value.Date);
            App.Audit.Log("TERMINATE", FeatureCode, "TENANT", c.TenantContractId, c.ShopName);
        }, $"{c.ShopName} を解約しました。区画は空きに戻しました。");
    }
}

/// <summary>テナント売上の報告と、歩合賃料を含む月次請求の作成。</summary>
public sealed class TenantSalesForm : ListFormBase
{
    private readonly ComboBox _month;

    public TenantSalesForm() : base("TENANT_SALES", "テナント売上・歩合賃料")
    {
        AddButton("売上を報告", (_, _) => ReportSales(), requireEdit: true);
        AddButton("この月の賃料を請求", (_, _) => CreateInvoices(), requireEdit: true);
        AddStandardButtons();

        var months = new List<Ui.Choice>();
        for (var i = 0; i < 13; i++)
        {
            var month = DateTime.Today.AddMonths(-i);
            months.Add(new Ui.Choice(month.ToString("yyyyMM"), month.ToString("yyyy年M月")));
        }
        _month = AddFilterCombo("対象年月", months, 140);

        AddColumn("対象年月", nameof(TenantSales.SalesYmDisplay), 110);
        AddColumn("区画", nameof(TenantSales.UnitCode), 80);
        AddColumn("店舗名", nameof(TenantSales.ShopName), 260);
        AddMoneyColumn("報告売上", nameof(TenantSales.SalesAmount), 150);
        AddMoneyColumn("確定賃料", nameof(TenantSales.RentAmount), 140);
        AddDateColumn("報告日", nameof(TenantSales.ReportedDate));
        AddColumn("請求", nameof(TenantSales.InvoiceId), 70);
    }

    protected override void LoadData()
    {
        var rows = App.Development.GetTenantSales(Value(_month));
        Bind(rows, $"売上合計 {rows.Sum(r => r.SalesAmount):N0} 円 / 確定賃料合計 {rows.Sum(r => r.RentAmount):N0} 円");
    }

    private void ReportSales()
    {
        if (!RequireEdit()) return;

        var contracts = App.Development.GetTenantContracts(status: "ACTIVE");
        if (contracts.Count == 0)
        {
            Ui.Warn(this, "契約中のテナントがありません。");
            return;
        }

        var dialog = new EditDialog("テナント売上の報告", 560);
        var contract = dialog.AddPicker("テナント契約", contracts, c => c.TenantContractId, null, allowEmpty: false);
        var ym = dialog.AddText("対象年月 (YYYYMM)", Value(_month) ?? DateTime.Today.ToString("yyyyMM"), 6, required: true);
        var amount = dialog.AddNumber("報告売上 (税抜)", 0);
        var date = dialog.AddDate("報告日", DateTime.Today);
        dialog.AddReadOnly("", "固定賃料と歩合賃料 (売上 × 歩合率) の高い方を確定賃料にします。");

        dialog.Validate(() => contract.SelectedItem is TenantContract ? null : "テナント契約を選んでください。");
        dialog.Validate(() => ym.Text.Length == 6 && int.TryParse(ym.Text, out _) ? null : "対象年月は YYYYMM 形式で入力してください。");

        if (!dialog.Ask(this)) return;

        var target = EditDialog.ItemOf<TenantContract>(contract)!;

        Run(() =>
        {
            var rent = App.Development.ReportSales(target.TenantContractId, ym.Text.Trim(), amount.Value, date.Value.Date);
            App.Audit.Log("REPORT", FeatureCode, "TENANT", target.TenantContractId, $"{ym.Text} 売上 {amount.Value:N0}");
            SetStatus($"{target.ShopName} の確定賃料は {rent:N0} 円です " +
                      $"(固定 {target.BaseRent:N0} 円 / 歩合率 {target.SalesRatePct:0.0}%)。");
        });
    }

    private void CreateInvoices()
    {
        if (!RequireEdit()) return;

        var ym = Value(_month);
        if (ym is null) return;

        if (!Ui.Confirm(this, $"{ym[..4]}年{ym[4..]}月分のテナント賃料を請求します。\n" +
                              "売上報告がある契約は歩合精算後の賃料、無い契約は固定賃料で作成します。"))
            return;

        Run(() =>
        {
            var count = App.Development.CreateMonthlyInvoices(ym, DateTime.Today, App.UserId);
            App.Audit.Log("BILLING", FeatureCode, detail: $"{ym} テナント請求 {count} 件");
            SetStatus(count == 0 ? "作成対象がありません (既に請求済みです)。" : $"{count} 件の請求を作成しました。");
        });
    }
}
