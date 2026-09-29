namespace HousingErp.App.Forms;

/*====================================================================
 * ① 戸建住宅販売事業の画面
 *==================================================================*/

/// <summary>用地仕入。取得原価を区画へ按分するところまで行う。</summary>
public sealed class LandForm : ListFormBase
{
    private readonly ComboBox _status;

    public LandForm() : base("LAND", "用地仕入")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("区画へ原価按分", (_, _) => Allocate(), requireEdit: true);
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.LandStatuses));

        AddColumn("用地番号", nameof(LandAcquisition.LandNo), 130);
        AddColumn("用地名", nameof(LandAcquisition.LandName), 240);
        AddColumn("分譲地", nameof(LandAcquisition.SubdivisionName), 170);
        AddColumn("所在地", nameof(LandAcquisition.Address), 210);
        AddColumn("面積(m2)", nameof(LandAcquisition.LandArea), 90, "#,##0.00", alignRight: true);
        AddMoneyColumn("土地代金", nameof(LandAcquisition.LandPrice));
        AddMoneyColumn("仲介手数料", nameof(LandAcquisition.BrokerFee));
        AddMoneyColumn("その他費用", nameof(LandAcquisition.OtherCost));
        AddMoneyColumn("取得原価", nameof(LandAcquisition.TotalCost));
        AddMoneyColumn("坪単価", nameof(LandAcquisition.PricePerTsubo));
        AddDateColumn("契約日", nameof(LandAcquisition.ContractDate));
        AddDateColumn("決済日", nameof(LandAcquisition.SettlementDate));
        AddColumn("状態", nameof(LandAcquisition.Status) + "Name", 80);
    }

    protected override void LoadData() => Bind(App.Housing.GetLands(Value(_status)));

    protected override void OnNew() => Edit(new LandAcquisition { Status = "PLAN", ContractDate = DateTime.Today });

    protected override void OnEditSelected()
    {
        var land = RequireSelection<LandAcquisition>();
        if (land is not null) Edit(land);
    }

    private void Edit(LandAcquisition land)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(land.LandId == 0 ? "用地仕入の登録" : $"用地仕入の編集 ({land.LandNo})", 600);
        var name = dialog.AddText("用地名", land.LandName, 100, required: true);
        var subdivision = dialog.AddPicker("分譲地", App.Housing.GetSubdivisions(), s => s.SubdivisionId, land.SubdivisionId);
        var address = dialog.AddText("所在地", land.Address);
        var area = dialog.AddNumber("面積 (m2)", land.LandArea, 2);
        var seller = dialog.AddPicker("売主", App.Master.GetPartners(), p => p.PartnerId, land.SellerPartnerId);
        dialog.AddHeading("取得費用");
        var price = dialog.AddNumber("土地代金", land.LandPrice);
        var broker = dialog.AddNumber("仲介手数料", land.BrokerFee);
        var other = dialog.AddNumber("その他費用 (登記・測量など)", land.OtherCost);
        dialog.AddHeading("日程・状態");
        var contractDate = dialog.AddDate("契約日", land.ContractDate, allowEmpty: true);
        var settleDate = dialog.AddDate("決済日", land.SettlementDate, allowEmpty: true);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.LandStatuses, null), land.Status);
        var remarks = dialog.AddMemo("備考", land.Remarks);

        if (!dialog.Ask(this)) return;

        land.LandName = name.Text.Trim();
        land.SubdivisionId = EditDialog.IdOf<Subdivision>(subdivision, s => s.SubdivisionId);
        land.Address = EditDialog.TextOf(address);
        land.LandArea = area.Value;
        land.SellerPartnerId = EditDialog.IdOf<Partner>(seller, p => p.PartnerId);
        land.LandPrice = price.Value;
        land.BrokerFee = broker.Value;
        land.OtherCost = other.Value;
        land.ContractDate = EditDialog.DateOf(contractDate);
        land.SettlementDate = EditDialog.DateOf(settleDate);
        land.Status = EditDialog.CodeOf(status);
        land.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Housing.SaveLand(land, App.UserId);
            App.Audit.Log(land.LandId == 0 ? "CREATE" : "UPDATE", FeatureCode, "LAND", id, land.LandName);
        }, "用地仕入を保存しました。");
    }

    /// <summary>取得原価をその用地の区画へ面積按分する。</summary>
    private void Allocate()
    {
        var land = RequireSelection<LandAcquisition>();
        if (land is null || !RequireEdit()) return;

        if (!Ui.Confirm(this,
            $"{land.LandName} の取得原価 {land.TotalCost:N0} 円を、この用地の区画へ土地面積で按分します。\n" +
            "区画に既に入っている土地原価は上書きされます。"))
            return;

        Run(() =>
        {
            var count = App.Housing.AllocateLandCost(land.LandId);
            App.Audit.Log("ALLOCATE", FeatureCode, "LAND", land.LandId, $"{count} 区画へ按分");
            SetStatus(count == 0
                ? "この用地に紐づく区画がありません。区画側で用地を指定してください。"
                : $"{count} 区画へ按分しました。");
        });
    }
}

/// <summary>分譲地。区画の販売状況をまとめて見る。</summary>
public sealed class SubdivisionForm : ListFormBase
{
    private readonly ComboBox _status;

    public SubdivisionForm() : base("SUBDIVISION", "分譲地")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.SubdivisionStatuses));

        AddColumn("コード", nameof(Subdivision.SubdivisionCode), 90);
        AddColumn("分譲地名", nameof(Subdivision.SubdivisionName), 240);
        AddColumn("都道府県", nameof(Subdivision.Prefecture), 90);
        AddColumn("所在地", nameof(Subdivision.Address), 260);
        AddColumn("総区画数", nameof(Subdivision.TotalLots), 80, alignRight: true);
        AddColumn("登録区画", nameof(Subdivision.LotCount), 80, alignRight: true);
        AddColumn("成約", nameof(Subdivision.SoldCount), 70, alignRight: true);
        AddMoneyColumn("販売価格合計", nameof(Subdivision.TotalListPrice), 130);
        AddDateColumn("販売開始", nameof(Subdivision.SalesStartDate));
        AddColumn("状態", nameof(Subdivision.Status) + "Name", 80);
    }

    protected override void LoadData() => Bind(App.Housing.GetSubdivisions(Value(_status)));

    protected override void OnNew() => Edit(new Subdivision { Status = "PLAN" });

    protected override void OnEditSelected()
    {
        var item = RequireSelection<Subdivision>();
        if (item is not null) Edit(item);
    }

    private void Edit(Subdivision s)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(s.SubdivisionId == 0 ? "分譲地の登録" : $"分譲地の編集 ({s.SubdivisionCode})");
        var code = dialog.AddText("コード", s.SubdivisionCode, 12, required: true);
        var name = dialog.AddText("分譲地名", s.SubdivisionName, 100, required: true);
        var pref = dialog.AddText("都道府県", s.Prefecture, 10);
        var address = dialog.AddText("所在地", s.Address);
        var lots = dialog.AddNumber("総区画数", s.TotalLots);
        var start = dialog.AddDate("販売開始日", s.SalesStartDate, allowEmpty: true);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.SubdivisionStatuses, null), s.Status);
        var dept = dialog.AddPicker("担当部門", App.Master.GetDepartments(), d => d.DepartmentId, s.DepartmentId);
        var remarks = dialog.AddMemo("備考", s.Remarks);

        if (!dialog.Ask(this)) return;

        s.SubdivisionCode = code.Text.Trim();
        s.SubdivisionName = name.Text.Trim();
        s.Prefecture = EditDialog.TextOf(pref);
        s.Address = EditDialog.TextOf(address);
        s.TotalLots = (int)lots.Value;
        s.SalesStartDate = EditDialog.DateOf(start);
        s.Status = EditDialog.CodeOf(status);
        s.DepartmentId = EditDialog.IdOf<Department>(dept, d => d.DepartmentId);
        s.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Housing.SaveSubdivision(s);
            App.Audit.Log(s.SubdivisionId == 0 ? "CREATE" : "UPDATE", FeatureCode, "SUBDIVISION", id, s.SubdivisionName);
        }, "分譲地を保存しました。");
    }
}

/// <summary>住宅物件 (区画)。採算表示にも切り替えられる。</summary>
public sealed class LotForm : ListFormBase
{
    private readonly ComboBox _subdivision;
    private readonly ComboBox _status;
    private readonly ComboBox _saleType;
    private readonly TextBox _keyword;
    private bool _profitMode;

    public LotForm() : base("LOT", "住宅物件 (区画)")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("採算表示の切替", (_, _) => ToggleProfit());
        AddStandardButtons();

        var subdivisions = new List<Ui.Choice> { new("", "(すべて)") };
        subdivisions.AddRange(App.Housing.GetSubdivisions()
            .Select(s => new Ui.Choice(s.SubdivisionId.ToString(), s.SubdivisionName)));

        _subdivision = AddFilterCombo("分譲地", subdivisions, 200);
        _status = AddFilterCombo("状態", Ui.Choices(Codes.LotStatuses));
        _saleType = AddFilterCombo("販売区分", Ui.Choices(Codes.SaleTypes), 120);
        _keyword = AddFilterText("キーワード");

        BuildListColumns();
    }

    private void BuildListColumns()
    {
        Grid.Columns.Clear();
        AddColumn("区画番号", nameof(HouseLot.LotNo), 130);
        AddColumn("区画名", nameof(HouseLot.LotName), 240);
        AddColumn("分譲地", nameof(HouseLot.SubdivisionName), 170);
        AddColumn("区分", nameof(HouseLot.SaleTypeName), 70);
        AddColumn("間取り", nameof(HouseLot.FloorPlan), 70);
        AddColumn("土地(m2)", nameof(HouseLot.LandArea), 80, "#,##0.00", alignRight: true);
        AddColumn("建物(m2)", nameof(HouseLot.BuildingArea), 80, "#,##0.00", alignRight: true);
        AddMoneyColumn("販売価格", nameof(HouseLot.ListPrice));
        AddMoneyColumn("土地原価", nameof(HouseLot.LandCost));
        AddMoneyColumn("建築予算", nameof(HouseLot.BuildingBudget));
        AddColumn("状態", nameof(HouseLot.StatusName), 80);
        AddColumn("担当", nameof(HouseLot.SalesUserName), 90);
    }

    private void BuildProfitColumns()
    {
        Grid.Columns.Clear();
        AddColumn("区画番号", nameof(LotProfit.LotNo), 130);
        AddColumn("区画名", nameof(LotProfit.LotName), 240);
        AddColumn("分譲地", nameof(LotProfit.SubdivisionName), 170);
        AddColumn("状態", nameof(LotProfit.StatusName), 80);
        AddColumn("契約番号", nameof(LotProfit.ContractNo), 120);
        AddMoneyColumn("販売価格", nameof(LotProfit.ListPrice));
        AddMoneyColumn("契約金額", nameof(LotProfit.ContractAmount), 120);
        AddMoneyColumn("土地原価", nameof(LotProfit.LandCost));
        AddMoneyColumn("実際原価", nameof(LotProfit.ActualCost));
        AddMoneyColumn("原価合計", nameof(LotProfit.TotalCost));
        AddMoneyColumn("粗利", nameof(LotProfit.GrossProfit));
        AddColumn("粗利率(%)", nameof(LotProfit.ProfitRate), 80, "#,##0.0", alignRight: true);
    }

    private void ToggleProfit()
    {
        _profitMode = !_profitMode;
        if (_profitMode) BuildProfitColumns(); else BuildListColumns();
        SafeReload();
    }

    protected override void LoadData()
    {
        int? subdivisionId = int.TryParse(Value(_subdivision), out var id) ? id : null;

        if (_profitMode)
        {
            var rows = App.Housing.GetLotProfits(subdivisionId);
            Bind(rows, $"粗利合計 {rows.Sum(r => r.GrossProfit):N0} 円");
            return;
        }

        var lots = App.Housing.GetLots(subdivisionId, Value(_status), Value(_saleType), Value(_keyword));
        Bind(lots, $"販売価格合計 {lots.Sum(l => l.ListPrice):N0} 円");
    }

    protected override void AfterBind()
    {
        if (_profitMode) HighlightRows<LotProfit>(p => p.ContractAmount > 0 && p.GrossProfit < 0);
    }

    protected override void OnNew() => Edit(new HouseLot { Status = "PLAN", SaleType = "BUILT" });

    protected override void OnEditSelected()
    {
        if (_profitMode)
        {
            var profit = RequireSelection<LotProfit>();
            if (profit is null) return;
            var target = App.Housing.GetLot(profit.LotId);
            if (target is not null) Edit(target);
            return;
        }

        var lot = RequireSelection<HouseLot>();
        if (lot is not null) Edit(lot);
    }

    private void Edit(HouseLot lot)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(lot.LotId == 0 ? "区画の登録" : $"区画の編集 ({lot.LotNo})", 600);
        var name = dialog.AddText("区画名", lot.LotName, 100, required: true);
        var subdivision = dialog.AddPicker("分譲地", App.Housing.GetSubdivisions(), s => s.SubdivisionId, lot.SubdivisionId);
        var land = dialog.AddPicker("用地", App.Housing.GetLands(), l => l.LandId, lot.LandId);
        var saleType = dialog.AddCombo("販売区分", Ui.Choices(Codes.SaleTypes, null), lot.SaleType);
        var address = dialog.AddText("所在地", lot.Address);
        var landArea = dialog.AddNumber("土地面積 (m2)", lot.LandArea, 2);
        var buildingArea = dialog.AddNumber("建物面積 (m2)", lot.BuildingArea, 2);
        var floorPlan = dialog.AddText("間取り", lot.FloorPlan, 20);
        var plan = dialog.AddPicker("住宅商品", App.Master.GetItems("HOUSE"), i => i.ItemId, lot.PlanItemId);
        dialog.AddHeading("金額");
        var price = dialog.AddNumber("販売価格", lot.ListPrice);
        var landCost = dialog.AddNumber("土地原価", lot.LandCost);
        var budget = dialog.AddNumber("建築予算", lot.BuildingBudget);
        dialog.AddHeading("状態");
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.LotStatuses, null), lot.Status);
        var user = dialog.AddPicker("営業担当", App.Master.GetUsers(true), u => u.UserId, lot.SalesUserId);
        var completion = dialog.AddDate("完成予定日", lot.CompletionDate, allowEmpty: true);
        var remarks = dialog.AddMemo("備考", lot.Remarks);

        if (!dialog.Ask(this)) return;

        lot.LotName = name.Text.Trim();
        lot.SubdivisionId = EditDialog.IdOf<Subdivision>(subdivision, s => s.SubdivisionId);
        lot.LandId = EditDialog.IdOf<LandAcquisition>(land, l => l.LandId);
        lot.SaleType = EditDialog.CodeOf(saleType);
        lot.Address = EditDialog.TextOf(address);
        lot.LandArea = landArea.Value;
        lot.BuildingArea = buildingArea.Value;
        lot.FloorPlan = EditDialog.TextOf(floorPlan);
        lot.PlanItemId = EditDialog.IdOf<Item>(plan, i => i.ItemId);
        lot.ListPrice = price.Value;
        lot.LandCost = landCost.Value;
        lot.BuildingBudget = budget.Value;
        lot.Status = EditDialog.CodeOf(status);
        lot.SalesUserId = EditDialog.IdOf<User>(user, u => u.UserId);
        lot.CompletionDate = EditDialog.DateOf(completion);
        lot.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Housing.SaveLot(lot);
            App.Audit.Log(lot.LotId == 0 ? "CREATE" : "UPDATE", FeatureCode, "LOT", id, lot.LotName);
        }, "区画を保存しました。");
    }
}

/// <summary>見込客と商談履歴。</summary>
public sealed class LeadForm : ListFormBase
{
    private readonly ComboBox _status;
    private readonly TextBox _keyword;

    public LeadForm() : base("LEAD", "見込客・商談")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("商談履歴", (_, _) => ShowVisits());
        AddButton("反響元の分析", (_, _) => ShowConversion());
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.LeadStatuses));
        _keyword = AddFilterText("氏名・電話");

        AddColumn("反響番号", nameof(Lead.LeadNo), 120);
        AddColumn("氏名", nameof(Lead.LeadName), 130);
        AddColumn("フリガナ", nameof(Lead.LeadKana), 130);
        AddColumn("電話", nameof(Lead.Tel), 120);
        AddColumn("反響元", nameof(Lead.SourceTypeName), 120);
        AddDateColumn("反響日", nameof(Lead.InquiryDate));
        AddColumn("希望エリア", nameof(Lead.DesiredArea), 100);
        AddMoneyColumn("予算", nameof(Lead.BudgetAmount));
        AddColumn("ランク", nameof(Lead.Rank), 60);
        AddColumn("状態", nameof(Lead.StatusName), 80);
        AddColumn("商談回数", nameof(Lead.VisitCount), 80, alignRight: true);
        AddDateColumn("最終商談", nameof(Lead.LastVisitDate));
        AddColumn("担当", nameof(Lead.SalesUserName), 90);
    }

    protected override void LoadData() =>
        Bind(App.Housing.GetLeads(Value(_status), null, Value(_keyword)));

    protected override void OnNew() =>
        Edit(new Lead { InquiryDate = DateTime.Today, Status = "OPEN", Rank = "C", SalesUserId = App.UserId });

    protected override void OnEditSelected()
    {
        var lead = RequireSelection<Lead>();
        if (lead is not null) Edit(lead);
    }

    private void Edit(Lead lead)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(lead.LeadId == 0 ? "見込客の登録" : $"見込客の編集 ({lead.LeadNo})", 600);
        var name = dialog.AddText("氏名", lead.LeadName, 60, required: true);
        var kana = dialog.AddText("フリガナ", lead.LeadKana, 60);
        var tel = dialog.AddText("電話番号", lead.Tel, 20);
        var email = dialog.AddText("メールアドレス", lead.Email, 120);
        var address = dialog.AddText("住所", lead.Address);
        dialog.AddHeading("反響内容");
        var source = dialog.AddCombo("反響元", Ui.Choices(Codes.LeadSources, null), lead.SourceType);
        var inquiry = dialog.AddDate("反響日", lead.InquiryDate);
        var area = dialog.AddText("希望エリア", lead.DesiredArea, 60);
        var budget = dialog.AddNumber("ご予算", lead.BudgetAmount);
        var family = dialog.AddNumber("ご家族人数", lead.FamilySize);
        var rank = dialog.AddCombo("ランク", new List<Ui.Choice>
        {
            new("A", "A (契約間近)"), new("B", "B (商談中)"), new("C", "C (情報収集)"), new("D", "D (見込薄)"),
        }, lead.Rank);
        dialog.AddHeading("進捗");
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.LeadStatuses, null), lead.Status);
        var user = dialog.AddPicker("営業担当", App.Master.GetUsers(true), u => u.UserId, lead.SalesUserId);
        var lost = dialog.AddText("失注理由", lead.LostReason);
        var remarks = dialog.AddMemo("備考", lead.Remarks);

        if (!dialog.Ask(this)) return;

        lead.LeadName = name.Text.Trim();
        lead.LeadKana = EditDialog.TextOf(kana);
        lead.Tel = EditDialog.TextOf(tel);
        lead.Email = EditDialog.TextOf(email);
        lead.Address = EditDialog.TextOf(address);
        lead.SourceType = EditDialog.CodeOf(source);
        lead.InquiryDate = inquiry.Value.Date;
        lead.DesiredArea = EditDialog.TextOf(area);
        lead.BudgetAmount = budget.Value;
        lead.FamilySize = (int)family.Value;
        lead.Rank = EditDialog.CodeOf(rank);
        lead.Status = EditDialog.CodeOf(status);
        lead.SalesUserId = EditDialog.IdOf<User>(user, u => u.UserId);
        lead.LostReason = EditDialog.TextOf(lost);
        lead.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Housing.SaveLead(lead);
            App.Audit.Log(lead.LeadId == 0 ? "CREATE" : "UPDATE", FeatureCode, "LEAD", id, lead.LeadName);
        }, "見込客を保存しました。");
    }

    private void ShowVisits()
    {
        var lead = RequireSelection<Lead>();
        if (lead is null) return;
        new VisitLogDialog(lead).ShowDialog(this);
        SafeReload();
    }

    private void ShowConversion()
    {
        var rows = App.Housing.LeadConversionBySource();
        var text = string.Join("\n", rows.Select(r =>
            $"{Codes.LeadSourceName(r.SourceType),-14} 反響 {r.Total,4} 件 / 成約 {r.Contracted,3} 件 / 成約率 {r.Rate,5:0.0}%"));
        Ui.Info(this, $"反響元ごとの成約率\n\n{text}");
    }
}

/// <summary>1 人の見込客の商談履歴。</summary>
public sealed class VisitLogDialog : Form
{
    private readonly AppServices _app = AppServices.Current;
    private readonly Lead _lead;
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AutoGenerateColumns = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, RowHeadersVisible = false,
        BackgroundColor = Color.White,
    };

    public VisitLogDialog(Lead lead)
    {
        _lead = lead;
        Text = $"商談履歴 - {lead.LeadName} 様 ({lead.LeadNo})";
        Font = Ui.Body;
        ClientSize = new Size(940, 480);
        StartPosition = FormStartPosition.CenterParent;

        void Add(string header, string prop, int width, string? format = null)
        {
            var column = new DataGridViewTextBoxColumn { HeaderText = header, DataPropertyName = prop, Width = width };
            if (format is not null) column.DefaultCellStyle.Format = format;
            _grid.Columns.Add(column);
        }

        Add("日付", nameof(VisitLog.VisitDate), 95, "yyyy/MM/dd");
        Add("種別", nameof(VisitLog.VisitTypeName), 110);
        Add("対象区画", nameof(VisitLog.LotName), 180);
        Add("内容", nameof(VisitLog.Content), 320);
        Add("次のアクション", nameof(VisitLog.NextAction), 180);
        Add("予定日", nameof(VisitLog.NextActionDate), 95, "yyyy/MM/dd");
        Add("対応者", nameof(VisitLog.StaffUserName), 90);

        var toolbar = new ToolStrip { Dock = DockStyle.Top, RenderMode = ToolStripRenderMode.System };
        var add = new ToolStripButton("商談を記録") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        add.Click += (_, _) => Edit(new VisitLog { LeadId = lead.LeadId, VisitDate = DateTime.Today, StaffUserId = _app.UserId });
        var edit = new ToolStripButton("編集") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        edit.Click += (_, _) => { if (_grid.CurrentRow?.DataBoundItem is VisitLog v) Edit(v); };
        toolbar.Items.Add(add);
        toolbar.Items.Add(edit);

        Controls.Add(_grid);
        Controls.Add(toolbar);
        Load += (_, _) => Reload();
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Rows[e.RowIndex].DataBoundItem is VisitLog v) Edit(v);
        };
    }

    private void Reload() => _grid.DataSource = _app.Housing.GetVisits(_lead.LeadId);

    private void Edit(VisitLog visit)
    {
        var dialog = new EditDialog(visit.VisitId == 0 ? "商談の記録" : "商談の編集", 620);
        var date = dialog.AddDate("日付", visit.VisitDate);
        var type = dialog.AddCombo("種別", Ui.Choices(Codes.VisitTypes, null), visit.VisitType);
        var lot = dialog.AddPicker("対象区画", _app.Housing.GetLots(), l => l.LotId, visit.LotId);
        var content = dialog.AddMemo("内容", visit.Content, 110);
        var next = dialog.AddText("次のアクション", visit.NextAction);
        var nextDate = dialog.AddDate("次回予定日", visit.NextActionDate, allowEmpty: true);
        var user = dialog.AddPicker("対応者", _app.Master.GetUsers(true), u => u.UserId, visit.StaffUserId);
        dialog.Require("内容", () => !string.IsNullOrWhiteSpace(content.Text));

        if (!dialog.Ask(this)) return;

        visit.VisitDate = date.Value.Date;
        visit.VisitType = EditDialog.CodeOf(type);
        visit.LotId = EditDialog.IdOf<HouseLot>(lot, l => l.LotId);
        visit.Content = content.Text.Trim();
        visit.NextAction = EditDialog.TextOf(next);
        visit.NextActionDate = EditDialog.DateOf(nextDate);
        visit.StaffUserId = EditDialog.IdOf<User>(user, u => u.UserId);

        try
        {
            _app.Housing.SaveVisit(visit);
            Reload();
        }
        catch (Exception ex)
        {
            Ui.ShowError(this, ex);
        }
    }
}
