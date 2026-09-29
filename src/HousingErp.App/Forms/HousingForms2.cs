namespace HousingErp.App.Forms;

/// <summary>売買契約・建築請負契約。申請から資金計画・請求・引渡しまでを扱う。</summary>
public sealed class SalesContractForm : ListFormBase
{
    private readonly ComboBox _status;
    private readonly TextBox _keyword;

    public SalesContractForm() : base("SALES_CONTRACT", "売買契約")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("承認申請", (_, _) => Submit(), requireEdit: true);
        AddButton("資金計画", (_, _) => ShowSchedule(), requireEdit: true);
        AddButton("引渡し登録", (_, _) => RegisterHandover(), requireEdit: true);
        AddButton("解約", (_, _) => CancelContract(), requireEdit: true);
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.ContractStatuses));
        _keyword = AddFilterText("顧客・契約番号");

        AddColumn("契約番号", nameof(SalesContract.ContractNo), 120);
        AddDateColumn("契約日", nameof(SalesContract.ContractDate));
        AddColumn("区画", nameof(SalesContract.LotName), 230);
        AddColumn("契約者", nameof(SalesContract.PartnerName), 130);
        AddColumn("契約種別", nameof(SalesContract.ContractTypeName), 100);
        AddMoneyColumn("土地代金", nameof(SalesContract.LandPrice));
        AddMoneyColumn("建物代金", nameof(SalesContract.BuildingPrice));
        AddMoneyColumn("オプション", nameof(SalesContract.OptionPrice));
        AddMoneyColumn("消費税", nameof(SalesContract.TaxAmount));
        AddMoneyColumn("契約総額", nameof(SalesContract.TotalAmount), 120);
        AddMoneyColumn("借入額", nameof(SalesContract.LoanAmount));
        AddColumn("融資", nameof(SalesContract.LoanBankName), 130);
        AddDateColumn("引渡予定", nameof(SalesContract.PlannedHandover));
        AddColumn("状態", nameof(SalesContract.StatusName), 90);
        AddColumn("担当", nameof(SalesContract.SalesUserName), 90);
    }

    protected override void LoadData()
    {
        var rows = App.Contracts.Search(Value(_status), null, Value(_keyword));
        Bind(rows, $"契約総額 {rows.Sum(r => r.TotalAmount):N0} 円");
    }

    protected override void OnNew() =>
        Edit(new SalesContract { ContractDate = DateTime.Today, Status = "DRAFT", SalesUserId = App.UserId });

    protected override void OnEditSelected()
    {
        var contract = RequireSelection<SalesContract>();
        if (contract is not null) Edit(contract);
    }

    private void Edit(SalesContract c)
    {
        if (!RequireEdit()) return;

        if (c.Status is "APPROVED" or "DELIVERED" &&
            !Ui.Confirm(this, "承認済の契約です。金額を変更すると資金計画と合わなくなります。編集しますか?"))
            return;

        var dialog = new EditDialog(c.ContractId == 0 ? "契約の登録" : $"契約の編集 ({c.ContractNo})", 620);
        var date = dialog.AddDate("契約日", c.ContractDate);
        var lot = dialog.AddPicker("区画", App.Housing.GetLots(), l => l.LotId, c.LotId == 0 ? null : c.LotId, allowEmpty: false);
        var partner = dialog.AddPicker("契約者", App.Master.GetPartners("CUSTOMER"), p => p.PartnerId,
                                       c.PartnerId == 0 ? null : c.PartnerId, allowEmpty: false);
        var lead = dialog.AddPicker("見込客", App.Housing.GetLeads(), l => l.LeadId, c.LeadId);
        var type = dialog.AddCombo("契約種別", Ui.Choices(Codes.ContractTypes, null), c.ContractType);
        dialog.AddHeading("契約金額 (消費税は建物とオプションにのみ課税)");
        var landPrice = dialog.AddNumber("土地代金", c.LandPrice);
        var buildingPrice = dialog.AddNumber("建物代金", c.BuildingPrice);
        var optionPrice = dialog.AddNumber("オプション", c.OptionPrice);
        dialog.AddHeading("資金");
        var deposit = dialog.AddNumber("手付金", c.DepositAmount);
        var loan = dialog.AddNumber("借入額", c.LoanAmount);
        var bank = dialog.AddPicker("融資金融機関", App.Master.GetPartners("BANK"), p => p.PartnerId, c.LoanBankId);
        var approved = dialog.AddCheck("ローン", c.LoanApproved, "本審査承認済");
        dialog.AddHeading("その他");
        var handover = dialog.AddDate("引渡予定日", c.PlannedHandover, allowEmpty: true);
        var user = dialog.AddPicker("営業担当", App.Master.GetUsers(true), u => u.UserId, c.SalesUserId);
        var remarks = dialog.AddMemo("備考", c.Remarks);

        dialog.Validate(() => lot.SelectedItem is HouseLot ? null : "区画を選んでください。");
        dialog.Validate(() => partner.SelectedItem is Partner ? null : "契約者を選んでください。");

        if (!dialog.Ask(this)) return;

        c.ContractDate = date.Value.Date;
        c.LotId = EditDialog.IdOf<HouseLot>(lot, l => l.LotId) ?? 0;
        c.PartnerId = EditDialog.IdOf<Partner>(partner, p => p.PartnerId) ?? 0;
        c.LeadId = EditDialog.IdOf<Lead>(lead, l => l.LeadId);
        c.ContractType = EditDialog.CodeOf(type);
        c.LandPrice = landPrice.Value;
        c.BuildingPrice = buildingPrice.Value;
        c.OptionPrice = optionPrice.Value;
        c.DepositAmount = deposit.Value;
        c.LoanAmount = loan.Value;
        c.LoanBankId = EditDialog.IdOf<Partner>(bank, p => p.PartnerId);
        c.LoanApproved = approved.Checked;
        c.PlannedHandover = EditDialog.DateOf(handover);
        c.SalesUserId = EditDialog.IdOf<User>(user, u => u.UserId);
        c.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Contracts.Save(c, App.UserId);
            App.Audit.Log(c.ContractId == 0 ? "CREATE" : "UPDATE", FeatureCode, "CONTRACT", id, c.ContractNo);
            SetStatus($"契約総額 {c.TotalAmount:N0} 円 (うち消費税 {c.TaxAmount:N0} 円) で保存しました。");
        });
    }

    private void Submit()
    {
        var c = RequireSelection<SalesContract>();
        if (c is null || !RequireEdit()) return;

        if (c.Status is not ("DRAFT" or "PENDING"))
        {
            Ui.Warn(this, "作成中の契約だけが申請できます。");
            return;
        }

        var route = App.Approval.GetRoute("CONTRACT", "01", c.TotalAmount);
        var steps = route.Count == 0 ? "(承認ルート未設定のため即時承認)" : string.Join(" → ", route.Select(r => r.StepName));

        if (!Ui.Confirm(this, $"{c.ContractNo} ({c.TotalAmount:N0} 円) を申請します。\n\n承認ルート : {steps}")) return;

        Run(() =>
        {
            App.Contracts.Submit(c.ContractId, App.UserId);
            App.Audit.Log("SUBMIT", FeatureCode, "CONTRACT", c.ContractId, c.ContractNo);
        }, $"{c.ContractNo} を申請しました。");
    }

    private void ShowSchedule()
    {
        var c = RequireSelection<SalesContract>();
        if (c is null) return;
        new ContractScheduleDialog(c.ContractId).ShowDialog(this);
        SafeReload();
    }

    private void RegisterHandover()
    {
        var c = RequireSelection<SalesContract>();
        if (c is null || !RequireEdit()) return;

        if (c.Status is not ("APPROVED" or "DELIVERED"))
        {
            Ui.Warn(this, "承認済の契約だけが引渡しできます。");
            return;
        }

        var dialog = new EditDialog($"引渡しの登録 ({c.ContractNo})", 560);
        dialog.AddReadOnly("区画", c.LotName);
        dialog.AddReadOnly("契約者", c.PartnerName);
        var date = dialog.AddDate("引渡日", c.PlannedHandover ?? DateTime.Today);
        var inspection = dialog.AddDate("施主検査日", (c.PlannedHandover ?? DateTime.Today).AddDays(-7), allowEmpty: true);
        var defects = dialog.AddNumber("検査時の指摘件数", 0);
        var keys = dialog.AddNumber("鍵の本数", 3);
        var user = dialog.AddPicker("立会担当", App.Master.GetUsers(true), u => u.UserId, App.UserId);
        var remarks = dialog.AddMemo("備考", "");
        dialog.AddReadOnly("", "引渡しと同時に、アフター事業の物件台帳・保証・定期点検の予定を作ります。");

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            var handoverId = App.Contracts.RegisterHandover(new Handover
            {
                ContractId = c.ContractId,
                LotId = c.LotId,
                HandoverDate = date.Value.Date,
                InspectionDate = EditDialog.DateOf(inspection),
                DefectCount = (int)defects.Value,
                KeyCount = (int)keys.Value,
                StaffUserId = EditDialog.IdOf<User>(user, u => u.UserId),
                Status = "DONE",
                Remarks = EditDialog.TextOf(remarks),
            });

            var propertyId = App.After.RegisterDeliveredProperty(handoverId, App.UserId);
            var inspections = App.After.GetInspections(propertyId: propertyId).Count;
            var warranties = App.After.GetWarranties(propertyId).Count;

            App.Audit.Log("HANDOVER", FeatureCode, "CONTRACT", c.ContractId, c.ContractNo);
            SetStatus($"引渡しを登録しました。保証 {warranties} 件 / 定期点検 {inspections} 件を作成しました。");
        });
    }

    private void CancelContract()
    {
        var c = RequireSelection<SalesContract>();
        if (c is null || !RequireEdit()) return;

        var dialog = new EditDialog($"契約の解約 ({c.ContractNo})", 520);
        dialog.AddReadOnly("区画", c.LotName);
        dialog.AddReadOnly("契約者", c.PartnerName);
        var reason = dialog.AddMemo("解約理由", "", 70);
        dialog.Require("解約理由", () => !string.IsNullOrWhiteSpace(reason.Text));

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            App.Contracts.CancelContract(c.ContractId, reason.Text.Trim(), App.UserId);
            App.Audit.Log("CANCEL", FeatureCode, "CONTRACT", c.ContractId, c.ContractNo);
        }, $"{c.ContractNo} を解約しました。区画は販売中に戻しました。");
    }
}

/// <summary>契約 1 件の資金計画。回ごとに請求を起こす。</summary>
public sealed class ContractScheduleDialog : Form
{
    private readonly AppServices _app = AppServices.Current;
    private readonly int _contractId;
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AutoGenerateColumns = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, RowHeadersVisible = false,
        BackgroundColor = Color.White,
    };
    private readonly Label _summary = new() { Dock = DockStyle.Bottom, Height = 28, Padding = new Padding(8, 6, 0, 0) };

    public ContractScheduleDialog(int contractId)
    {
        _contractId = contractId;
        var contract = _app.Contracts.Get(contractId);

        Text = $"資金計画 - {contract?.ContractNo} {contract?.PartnerName}";
        Font = Ui.Body;
        ClientSize = new Size(880, 420);
        StartPosition = FormStartPosition.CenterParent;

        void Add(string header, string prop, int width, string? format = null, bool right = false)
        {
            var column = new DataGridViewTextBoxColumn { HeaderText = header, DataPropertyName = prop, Width = width };
            if (format is not null) column.DefaultCellStyle.Format = format;
            if (right) column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _grid.Columns.Add(column);
        }

        Add("回", nameof(ContractSchedule.SeqNo), 45, right: true);
        Add("区分", nameof(ContractSchedule.PaymentTypeName), 110);
        Add("予定日", nameof(ContractSchedule.PlannedDate), 95, "yyyy/MM/dd");
        Add("予定金額", nameof(ContractSchedule.PlannedAmount), 120, "#,##0", right: true);
        Add("入金額", nameof(ContractSchedule.ReceivedAmount), 120, "#,##0", right: true);
        Add("入金日", nameof(ContractSchedule.ReceivedDate), 95, "yyyy/MM/dd");
        Add("状態", nameof(ContractSchedule.StatusName), 80);
        Add("摘要", nameof(ContractSchedule.Note), 200);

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

        Button("標準の資金計画を作成", () =>
        {
            var count = _app.Contracts.CreateStandardSchedule(_contractId);
            if (count == 0) Ui.Info(this, "既に資金計画が登録されています。");
        });
        Button("この回を請求する", BillSelected);

        Controls.Add(_grid);
        Controls.Add(_summary);
        Controls.Add(toolbar);
        Load += (_, _) => Reload();
    }

    private void Reload()
    {
        var rows = _app.Contracts.GetSchedules(_contractId);
        _grid.DataSource = rows;
        _summary.Text = $"予定合計 {rows.Sum(r => r.PlannedAmount):N0} 円 / 入金済 {rows.Sum(r => r.ReceivedAmount):N0} 円";
    }

    private void BillSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem is not ContractSchedule schedule)
        {
            Ui.Warn(this, "請求する回を選んでください。");
            return;
        }
        if (schedule.InvoiceId.HasValue)
        {
            Ui.Warn(this, "この回は既に請求済です。");
            return;
        }
        if (!Ui.Confirm(this, $"{schedule.SeqNo} 回目 ({schedule.PaymentTypeName}) {schedule.PlannedAmount:N0} 円を請求します。")) return;

        var invoiceId = _app.Contracts.BillSchedule(schedule.ScheduleId, _app.UserId);
        _app.Audit.Log("BILL", "SALES_CONTRACT", "CONTRACT", _contractId, $"請求 {invoiceId}");
        Ui.Info(this, "請求を作成しました。請求一覧から確認できます。");
    }
}

/// <summary>工事。工程の実績入力と原価計上を行う。</summary>
public sealed class ConstructionForm : ListFormBase
{
    private readonly ComboBox _segment;
    private readonly ComboBox _status;
    private readonly TextBox _keyword;

    public ConstructionForm() : base("CONSTRUCTION", "工事進捗")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("工程", (_, _) => ShowProgress(), requireEdit: true);
        AddButton("原価計上", (_, _) => RegisterCost(), requireEdit: true);
        AddStandardButtons();

        _segment = AddFilterCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.ShortName)), 130);
        _status = AddFilterCombo("状態", Ui.Choices(Codes.ConstructionStatuses));
        _keyword = AddFilterText("工事名");

        AddColumn("工事番号", nameof(Construction.ConstructionNo), 120);
        AddColumn("工事名", nameof(Construction.ConstructionName), 250);
        AddColumn("区画", nameof(Construction.LotName), 200);
        AddColumn("施工業者", nameof(Construction.ContractorName), 180);
        AddDateColumn("着工予定", nameof(Construction.PlannedStart));
        AddDateColumn("完成予定", nameof(Construction.PlannedEnd));
        AddDateColumn("着工実績", nameof(Construction.ActualStart));
        AddDateColumn("完成実績", nameof(Construction.ActualEnd));
        AddColumn("進捗(%)", nameof(Construction.ProgressRate), 75, "#,##0.0", alignRight: true);
        AddMoneyColumn("実行予算", nameof(Construction.BudgetAmount));
        AddMoneyColumn("実際原価", nameof(Construction.ActualCost));
        AddMoneyColumn("予算差額", nameof(Construction.CostVariance));
        AddColumn("状態", nameof(Construction.StatusName), 80);
        AddColumn("現場担当", nameof(Construction.SiteManagerName), 90);
    }

    protected override void LoadData()
    {
        var rows = App.Constructions.Search(Value(_segment), Value(_status), Value(_keyword));
        Bind(rows, $"予算超過 {rows.Count(r => r.IsOverBudget)} 件");
    }

    protected override void AfterBind() => HighlightRows<Construction>(c => c.IsOverBudget);

    protected override void OnNew() => Edit(new Construction
    {
        SegmentCode = "01", Status = "PLAN",
        PlannedStart = DateTime.Today, PlannedEnd = DateTime.Today.AddDays(120),
        SiteManagerId = App.UserId,
    });

    protected override void OnEditSelected()
    {
        var item = RequireSelection<Construction>();
        if (item is not null) Edit(item);
    }

    private void Edit(Construction c)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(c.ConstructionId == 0 ? "工事の登録" : $"工事の編集 ({c.ConstructionNo})", 600);
        var name = dialog.AddText("工事名", c.ConstructionName, 100, required: true);
        var segment = dialog.AddCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.SegmentName), null), c.SegmentCode);
        var lot = dialog.AddPicker("区画", App.Housing.GetLots(), l => l.LotId, c.LotId);
        var project = dialog.AddPicker("開発プロジェクト", App.Development.GetProjects(), p => p.DevProjectId, c.DevProjectId);
        var contractor = dialog.AddPicker("施工業者", App.Master.GetPartners("SUBCON"), p => p.PartnerId, c.ContractorId);
        dialog.AddHeading("日程");
        var plannedStart = dialog.AddDate("着工予定日", c.PlannedStart, allowEmpty: true);
        var plannedEnd = dialog.AddDate("完成予定日", c.PlannedEnd, allowEmpty: true);
        var actualStart = dialog.AddDate("着工実績日", c.ActualStart, allowEmpty: true);
        var actualEnd = dialog.AddDate("完成実績日", c.ActualEnd, allowEmpty: true);
        dialog.AddHeading("金額・状態");
        var budget = dialog.AddNumber("実行予算", c.BudgetAmount);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.ConstructionStatuses, null), c.Status);
        var manager = dialog.AddPicker("現場担当", App.Master.GetUsers(true), u => u.UserId, c.SiteManagerId);
        var remarks = dialog.AddMemo("備考", c.Remarks);

        if (!dialog.Ask(this)) return;

        c.ConstructionName = name.Text.Trim();
        c.SegmentCode = EditDialog.CodeOf(segment);
        c.LotId = EditDialog.IdOf<HouseLot>(lot, l => l.LotId);
        c.DevProjectId = EditDialog.IdOf<DevProject>(project, p => p.DevProjectId);
        c.ContractorId = EditDialog.IdOf<Partner>(contractor, p => p.PartnerId);
        c.PlannedStart = EditDialog.DateOf(plannedStart);
        c.PlannedEnd = EditDialog.DateOf(plannedEnd);
        c.ActualStart = EditDialog.DateOf(actualStart);
        c.ActualEnd = EditDialog.DateOf(actualEnd);
        c.BudgetAmount = budget.Value;
        c.Status = EditDialog.CodeOf(status);
        c.SiteManagerId = EditDialog.IdOf<User>(manager, u => u.UserId);
        c.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Constructions.Save(c);
            App.Audit.Log(c.ConstructionId == 0 ? "CREATE" : "UPDATE", FeatureCode, "CONSTRUCTION", id, c.ConstructionName);
        }, "工事を保存しました。");
    }

    private void ShowProgress()
    {
        var c = RequireSelection<Construction>();
        if (c is null) return;
        new ProgressDialog(c.ConstructionId).ShowDialog(this);
        SafeReload();
    }

    private void RegisterCost()
    {
        var c = RequireSelection<Construction>();
        if (c is null || !RequireEdit()) return;

        var dialog = new EditDialog($"原価計上 ({c.ConstructionNo})", 560);
        dialog.AddReadOnly("工事", c.ConstructionName);
        dialog.AddReadOnly("実行予算", $"{c.BudgetAmount:N0} 円 (実績 {c.ActualCost:N0} 円)");
        var date = dialog.AddDate("計上日", DateTime.Today);
        var costType = dialog.AddCombo("原価区分", Ui.Choices(Codes.CostTypes, null), "OUTSOURCE");
        var supplier = dialog.AddPicker("支払先", App.Master.GetPartners("SUBCON")
            .Concat(App.Master.GetPartners("SUPPLIER")).ToList(), p => p.PartnerId, c.ContractorId);
        var description = dialog.AddText("摘要", $"{c.ConstructionName} 出来高", 200, required: true);
        var amount = dialog.AddNumber("金額 (税抜)", 0);
        var payable = dialog.AddCheck("買掛金", true, "買掛金を計上する (支払管理へ回す)");
        dialog.Validate(() => amount.Value > 0 ? null : "金額を入力してください。");

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            var costId = App.Constructions.RegisterCost(new CostActual
            {
                CostDate = date.Value.Date,
                SegmentCode = c.SegmentCode,
                ConstructionId = c.ConstructionId,
                LotId = c.LotId,
                DevProjectId = c.DevProjectId,
                CostType = EditDialog.CodeOf(costType),
                SupplierId = EditDialog.IdOf<Partner>(supplier, p => p.PartnerId),
                Description = description.Text.Trim(),
                Amount = amount.Value,
            }, App.UserId, payable.Checked);

            App.Audit.Log("COST", FeatureCode, "CONSTRUCTION", c.ConstructionId, $"{amount.Value:N0} 円");
        }, $"原価 {amount.Value:N0} 円を計上しました。");
    }
}

/// <summary>工事 1 件の工程。実績日を入れると進捗率が進む。</summary>
public sealed class ProgressDialog : Form
{
    private readonly AppServices _app = AppServices.Current;
    private readonly int _constructionId;
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AutoGenerateColumns = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, RowHeadersVisible = false,
        BackgroundColor = Color.White,
    };
    private readonly Label _summary = new() { Dock = DockStyle.Bottom, Height = 28, Padding = new Padding(8, 6, 0, 0) };

    public ProgressDialog(int constructionId)
    {
        _constructionId = constructionId;
        var construction = _app.Constructions.Get(constructionId);

        Text = $"工程 - {construction?.ConstructionNo} {construction?.ConstructionName}";
        Font = Ui.Body;
        ClientSize = new Size(820, 420);
        StartPosition = FormStartPosition.CenterParent;

        void Add(string header, string prop, int width, string? format = null)
        {
            var column = new DataGridViewTextBoxColumn { HeaderText = header, DataPropertyName = prop, Width = width };
            if (format is not null) column.DefaultCellStyle.Format = format;
            _grid.Columns.Add(column);
        }

        Add("順", nameof(ConstructionProgress.StepNo), 45);
        Add("工程", nameof(ConstructionProgress.StepName), 180);
        Add("予定日", nameof(ConstructionProgress.PlannedDate), 95, "yyyy/MM/dd");
        Add("実績日", nameof(ConstructionProgress.ActualDate), 95, "yyyy/MM/dd");
        Add("進捗率", nameof(ConstructionProgress.ProgressRate), 70, "#,##0.0");
        Add("確認者", nameof(ConstructionProgress.CheckedByName), 90);
        Add("メモ", nameof(ConstructionProgress.Note), 220);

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

        Button("標準工程を作成", () =>
        {
            if (_app.Constructions.CreateStandardProgress(_constructionId) == 0)
                Ui.Info(this, "既に工程が登録されています。");
        });
        Button("実績を入力", CompleteSelected);

        Controls.Add(_grid);
        Controls.Add(_summary);
        Controls.Add(toolbar);
        Load += (_, _) => Reload();
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) { CompleteSelected(); Reload(); } };
    }

    private void Reload()
    {
        var rows = _app.Constructions.GetProgress(_constructionId);
        _grid.DataSource = rows;

        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.DataBoundItem is not ConstructionProgress step) continue;
            if (step.IsDelayed)
            {
                row.DefaultCellStyle.BackColor = Ui.AlertBack;
                row.DefaultCellStyle.ForeColor = Ui.Alert;
            }
            else if (step.IsDone)
            {
                row.DefaultCellStyle.ForeColor = Ui.Muted;
            }
        }

        var construction = _app.Constructions.Get(_constructionId);
        _summary.Text = $"進捗率 {construction?.ProgressRate:0.0}%   状態 {construction?.StatusName}   " +
                        $"遅延 {rows.Count(r => r.IsDelayed)} 工程";
    }

    private void CompleteSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem is not ConstructionProgress step)
        {
            Ui.Warn(this, "工程を選んでください。");
            return;
        }

        var dialog = new EditDialog($"工程実績 - {step.StepName}", 480);
        var date = dialog.AddDate("実績日", step.ActualDate ?? DateTime.Today);
        var note = dialog.AddMemo("メモ", step.Note, 60);
        if (!dialog.Ask(this)) return;

        _app.Constructions.CompleteStep(step.ProgressId, date.Value.Date, _app.UserId, EditDialog.TextOf(note));
    }
}
