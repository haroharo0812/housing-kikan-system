using System.ComponentModel;

namespace HousingErp.App.Forms;

/// <summary>実行予算。工事ごとに原価区分で内訳を組み、承認を通す。</summary>
public sealed class BudgetForm : ListFormBase
{
    private readonly ComboBox _status;

    public BudgetForm() : base("BUDGET", "実行予算")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("承認申請", (_, _) => Submit(), requireEdit: true);
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.BudgetStatuses));

        AddColumn("予算番号", nameof(Budget.BudgetNo), 120);
        AddColumn("予算名", nameof(Budget.BudgetName), 300);
        AddColumn("工事", nameof(Budget.ConstructionName), 240);
        AddMoneyColumn("予算総額", nameof(Budget.TotalAmount), 130);
        AddColumn("版", nameof(Budget.Version), 50, alignRight: true);
        AddColumn("状態", nameof(Budget.StatusName), 90);
    }

    protected override void LoadData()
    {
        var rows = App.Constructions.GetBudgets(null, Value(_status));
        Bind(rows, $"予算総額 {rows.Sum(r => r.TotalAmount):N0} 円");
    }

    protected override void OnNew() => Edit(new Budget { SegmentCode = "01", Status = "DRAFT", Version = 1 });

    protected override void OnEditSelected()
    {
        var budget = RequireSelection<Budget>();
        if (budget is null) return;
        var full = App.Constructions.GetBudget(budget.BudgetId);
        if (full is not null) Edit(full);
    }

    private void Edit(Budget budget)
    {
        if (!RequireEdit()) return;
        if (new BudgetDialog(budget).ShowDialog(this) == DialogResult.OK) SafeReload();
    }

    private void Submit()
    {
        var budget = RequireSelection<Budget>();
        if (budget is null || !RequireEdit()) return;

        if (budget.Status != "DRAFT")
        {
            Ui.Warn(this, "作成中の予算だけが申請できます。");
            return;
        }

        if (!Ui.Confirm(this, $"{budget.BudgetNo} ({budget.TotalAmount:N0} 円) を申請します。")) return;

        Run(() =>
        {
            App.Constructions.SubmitBudget(budget.BudgetId, App.UserId);
            App.Audit.Log("SUBMIT", FeatureCode, "BUDGET", budget.BudgetId, budget.BudgetNo);
        }, $"{budget.BudgetNo} を申請しました。");
    }
}

/// <summary>実行予算の入力。ヘッダと明細を 1 つのダイアログで編集する。</summary>
public sealed class BudgetDialog : Form
{
    private readonly AppServices _app = AppServices.Current;
    private readonly Budget _budget;
    private readonly BindingList<BudgetLine> _lines;
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, AutoGenerateColumns = false, RowHeadersVisible = false,
        AllowUserToAddRows = true, BackgroundColor = Color.White,
    };
    private readonly TextBox _name = new();
    private readonly ComboBox _construction = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _total = new() { Dock = DockStyle.Bottom, Height = 30, Font = Ui.SubHeading, Padding = new Padding(8, 6, 0, 0) };

    public BudgetDialog(Budget budget)
    {
        _budget = budget;
        _lines = new BindingList<BudgetLine>(budget.Lines.ToList());

        Text = budget.BudgetId == 0 ? "実行予算の登録" : $"実行予算の編集 ({budget.BudgetNo})";
        Font = Ui.Body;
        ClientSize = new Size(940, 520);
        StartPosition = FormStartPosition.CenterParent;

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top, ColumnCount = 4, Height = 70, Padding = new Padding(10, 8, 10, 4),
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _name.Text = budget.BudgetName;
        _name.Dock = DockStyle.Fill;
        _construction.Dock = DockStyle.Fill;
        _construction.Items.Add(new Ui.Choice("", "(未選択)"));
        foreach (var c in _app.Constructions.Search()) _construction.Items.Add(c);
        _construction.SelectedItem = _construction.Items.OfType<Construction>()
            .FirstOrDefault(c => c.ConstructionId == budget.ConstructionId) ?? _construction.Items[0];

        header.Controls.Add(new Label { Text = "予算名", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        header.Controls.Add(_name, 1, 0);
        header.Controls.Add(new Label { Text = "対象工事", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 2, 0);
        header.Controls.Add(_construction, 3, 0);

        BuildColumns();
        _grid.DataSource = _lines;
        _lines.ListChanged += (_, _) => UpdateTotal();
        _grid.CellEndEdit += (_, _) => { RecalcAmounts(); UpdateTotal(); };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 46,
            Padding = new Padding(10, 8, 14, 8), BackColor = Color.FromArgb(246, 248, 250),
        };
        var ok = new Button { Text = "保存", Width = 100, Height = 30 };
        var cancel = new Button { Text = "キャンセル", Width = 100, Height = 30, DialogResult = DialogResult.Cancel };
        var addStandard = new Button { Text = "標準の内訳を入れる", Width = 160, Height = 30 };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(addStandard);

        ok.Click += (_, _) => Save();
        addStandard.Click += (_, _) => AddStandardLines();

        Controls.Add(_grid);
        Controls.Add(_total);
        Controls.Add(buttons);
        Controls.Add(header);

        CancelButton = cancel;
        UpdateTotal();
    }

    private void BuildColumns()
    {
        var costType = new DataGridViewComboBoxColumn
        {
            HeaderText = "原価区分",
            DataPropertyName = nameof(BudgetLine.CostType),
            Width = 110,
            DataSource = Codes.CostTypes.Select(kv => new Ui.Choice(kv.Key, kv.Value)).ToList(),
            DisplayMember = nameof(Ui.Choice.Text),
            ValueMember = nameof(Ui.Choice.Value),
        };
        _grid.Columns.Add(costType);

        _grid.Columns.Add(new DataGridViewTextBoxColumn
        { HeaderText = "内容", DataPropertyName = nameof(BudgetLine.Description), Width = 280 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        { HeaderText = "数量", DataPropertyName = nameof(BudgetLine.Quantity), Width = 70, DefaultCellStyle = { Format = "#,##0.##", Alignment = DataGridViewContentAlignment.MiddleRight } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        { HeaderText = "単位", DataPropertyName = nameof(BudgetLine.UnitName), Width = 55 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        { HeaderText = "単価", DataPropertyName = nameof(BudgetLine.UnitPrice), Width = 110, DefaultCellStyle = { Format = "#,##0", Alignment = DataGridViewContentAlignment.MiddleRight } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        { HeaderText = "金額", DataPropertyName = nameof(BudgetLine.Amount), Width = 120, DefaultCellStyle = { Format = "#,##0", Alignment = DataGridViewContentAlignment.MiddleRight } });

        var supplier = new DataGridViewComboBoxColumn
        {
            HeaderText = "発注先",
            DataPropertyName = nameof(BudgetLine.SupplierId),
            Width = 180,
            DataSource = _app.Master.GetPartners("SUBCON").Concat(_app.Master.GetPartners("SUPPLIER")).ToList(),
            DisplayMember = nameof(Partner.PartnerName),
            ValueMember = nameof(Partner.PartnerId),
        };
        _grid.Columns.Add(supplier);
    }

    /// <summary>数量 × 単価で金額を埋める。金額を直接入れた行はそのままにする。</summary>
    private void RecalcAmounts()
    {
        foreach (var line in _lines)
        {
            if (line.Quantity > 0 && line.UnitPrice > 0) line.Amount = Math.Round(line.Quantity * line.UnitPrice, 0);
        }
        _grid.Refresh();
    }

    private void UpdateTotal() => _total.Text = $"予算総額 : {_lines.Sum(l => l.Amount):N0} 円";

    private void AddStandardLines()
    {
        var standard = new (string Type, string Description, decimal Ratio)[]
        {
            ("MATERIAL", "構造材・建材一式", 0.28m),
            ("OUTSOURCE", "基礎工事", 0.12m),
            ("OUTSOURCE", "大工工事", 0.22m),
            ("OUTSOURCE", "内装仕上工事", 0.14m),
            ("OUTSOURCE", "設備・電気工事", 0.13m),
            ("OUTSOURCE", "外構工事", 0.06m),
            ("EXPENSE", "現場経費・諸経費", 0.05m),
        };

        var baseAmount = (_construction.SelectedItem as Construction)?.BudgetAmount ?? 0m;
        foreach (var (type, description, ratio) in standard)
        {
            _lines.Add(new BudgetLine
            {
                CostType = type,
                Description = description,
                Quantity = 1,
                UnitName = "式",
                UnitPrice = Math.Round(baseAmount * ratio, 0),
                Amount = Math.Round(baseAmount * ratio, 0),
            });
        }
        UpdateTotal();
    }

    private void Save()
    {
        if (string.IsNullOrWhiteSpace(_name.Text))
        {
            Ui.Warn(this, "予算名を入力してください。");
            return;
        }

        var lines = _lines.Where(l => !string.IsNullOrWhiteSpace(l.Description)).ToList();
        if (lines.Count == 0)
        {
            Ui.Warn(this, "明細を 1 行以上入力してください。");
            return;
        }

        try
        {
            _budget.BudgetName = _name.Text.Trim();
            _budget.ConstructionId = (_construction.SelectedItem as Construction)?.ConstructionId;
            _budget.Lines = lines;

            var id = _app.Constructions.SaveBudget(_budget, _app.UserId);
            _app.Audit.Log(_budget.BudgetId == 0 ? "CREATE" : "UPDATE", "BUDGET", "BUDGET", id, _budget.BudgetName);

            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            Ui.ShowError(this, ex);
        }
    }
}

/// <summary>発注。承認を経て原価計上へつながる。</summary>
public sealed class PurchaseOrderForm : ListFormBase
{
    private readonly ComboBox _segment;
    private readonly ComboBox _status;

    public PurchaseOrderForm() : base("PURCHASE", "発注")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("承認申請", (_, _) => Submit(), requireEdit: true);
        AddStandardButtons();

        _segment = AddFilterCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.ShortName)), 130);
        _status = AddFilterCombo("状態", Ui.Choices(Codes.PurchaseStatuses));

        AddColumn("発注番号", nameof(PurchaseOrder.OrderNo), 140);
        AddDateColumn("発注日", nameof(PurchaseOrder.OrderDate));
        AddColumn("発注先", nameof(PurchaseOrder.SupplierName), 200);
        AddColumn("件名", nameof(PurchaseOrder.Subject), 300);
        AddColumn("工事", nameof(PurchaseOrder.ConstructionName), 200);
        AddMoneyColumn("金額", nameof(PurchaseOrder.Amount));
        AddMoneyColumn("消費税", nameof(PurchaseOrder.TaxAmount), 90);
        AddMoneyColumn("税込", nameof(PurchaseOrder.TotalAmount));
        AddDateColumn("納期", nameof(PurchaseOrder.DeliveryDate));
        AddColumn("状態", nameof(PurchaseOrder.StatusName), 90);
    }

    protected override void LoadData()
    {
        var rows = App.Constructions.GetOrders(Value(_segment), Value(_status));
        Bind(rows, $"発注金額 {rows.Sum(r => r.TotalAmount):N0} 円 (税込)");
    }

    protected override void OnNew() =>
        Edit(new PurchaseOrder { OrderDate = DateTime.Today, SegmentCode = "01", Status = "DRAFT" });

    protected override void OnEditSelected()
    {
        var order = RequireSelection<PurchaseOrder>();
        if (order is null) return;
        var full = App.Constructions.GetOrder(order.OrderId);
        if (full is not null) Edit(full);
    }

    private void Edit(PurchaseOrder order)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(order.OrderId == 0 ? "発注の登録" : $"発注の編集 ({order.OrderNo})", 600);
        var date = dialog.AddDate("発注日", order.OrderDate);
        var segment = dialog.AddCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.SegmentName), null), order.SegmentCode);
        var supplier = dialog.AddPicker("発注先", App.Master.GetPartners("SUBCON")
            .Concat(App.Master.GetPartners("SUPPLIER")).ToList(), p => p.PartnerId,
            order.SupplierId == 0 ? null : order.SupplierId, allowEmpty: false);
        var construction = dialog.AddPicker("対象工事", App.Constructions.Search(), c => c.ConstructionId, order.ConstructionId);
        var project = dialog.AddPicker("開発プロジェクト", App.Development.GetProjects(), p => p.DevProjectId, order.DevProjectId);
        var subject = dialog.AddText("件名", order.Subject, 200, required: true);
        var amount = dialog.AddNumber("発注金額 (税抜)", order.Amount);
        var delivery = dialog.AddDate("納期", order.DeliveryDate ?? DateTime.Today.AddDays(30), allowEmpty: true);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.PurchaseStatuses, null), order.Status);

        dialog.Validate(() => supplier.SelectedItem is Partner ? null : "発注先を選んでください。");
        dialog.Validate(() => amount.Value > 0 ? null : "発注金額を入力してください。");

        if (!dialog.Ask(this)) return;

        order.OrderDate = date.Value.Date;
        order.SegmentCode = EditDialog.CodeOf(segment);
        order.SupplierId = EditDialog.IdOf<Partner>(supplier, p => p.PartnerId) ?? 0;
        order.ConstructionId = EditDialog.IdOf<Construction>(construction, c => c.ConstructionId);
        order.DevProjectId = EditDialog.IdOf<DevProject>(project, p => p.DevProjectId);
        order.Subject = subject.Text.Trim();
        order.Amount = amount.Value;
        order.DeliveryDate = EditDialog.DateOf(delivery);
        order.Status = EditDialog.CodeOf(status);
        order.Lines.Clear();
        order.Lines.Add(new PurchaseOrderLine
        {
            CostType = "OUTSOURCE", Description = order.Subject, Quantity = 1, UnitName = "式",
            UnitPrice = order.Amount, Amount = order.Amount,
        });

        Run(() =>
        {
            var id = App.Constructions.SaveOrder(order, App.UserId);
            App.Audit.Log(order.OrderId == 0 ? "CREATE" : "UPDATE", FeatureCode, "PURCHASE", id, order.Subject);
            SetStatus($"税込 {order.TotalAmount:N0} 円で保存しました。");
        });
    }

    private void Submit()
    {
        var order = RequireSelection<PurchaseOrder>();
        if (order is null || !RequireEdit()) return;

        if (order.Status != "DRAFT")
        {
            Ui.Warn(this, "作成中の発注だけが申請できます。");
            return;
        }

        var route = App.Approval.GetRoute("PURCHASE", order.SegmentCode, order.TotalAmount);
        var steps = route.Count == 0 ? "(承認ルート未設定のため即時承認)" : string.Join(" → ", route.Select(r => r.StepName));
        if (!Ui.Confirm(this, $"{order.OrderNo} ({order.TotalAmount:N0} 円) を申請します。\n\n承認ルート : {steps}")) return;

        Run(() =>
        {
            App.Constructions.SubmitOrder(order.OrderId, App.UserId);
            App.Audit.Log("SUBMIT", FeatureCode, "PURCHASE", order.OrderId, order.OrderNo);
        }, $"{order.OrderNo} を申請しました。");
    }
}

/// <summary>引渡し一覧。アフター事業の物件台帳への登録状況も確認できる。</summary>
public sealed class HandoverForm : ListFormBase
{
    private readonly DateTimePicker _from;
    private readonly DateTimePicker _to;

    public HandoverForm() : base("HANDOVER", "引渡し")
    {
        AddButton("物件台帳へ登録", (_, _) => RegisterProperty(), requireEdit: true);
        AddStandardButtons();

        _from = AddFilterDate("引渡日", DateTime.Today.AddYears(-3));
        _to = AddFilterDate("〜", DateTime.Today.AddYears(1));

        AddColumn("引渡番号", nameof(Handover.HandoverNo), 130);
        AddDateColumn("引渡日", nameof(Handover.HandoverDate));
        AddColumn("契約番号", nameof(Handover.ContractNo), 120);
        AddColumn("区画", nameof(Handover.LotName), 250);
        AddColumn("引渡先", nameof(Handover.PartnerName), 140);
        AddDateColumn("施主検査", nameof(Handover.InspectionDate));
        AddColumn("指摘件数", nameof(Handover.DefectCount), 80, alignRight: true);
        AddColumn("鍵", nameof(Handover.KeyCount), 50, alignRight: true);
        AddColumn("立会担当", nameof(Handover.StaffUserName), 100);
        AddColumn("状態", nameof(Handover.StatusName), 80);
    }

    protected override void LoadData() => Bind(App.Contracts.GetHandovers(Value(_from), Value(_to)));

    private void RegisterProperty()
    {
        var handover = RequireSelection<Handover>();
        if (handover is null || !RequireEdit()) return;

        Run(() =>
        {
            var propertyId = App.After.RegisterDeliveredProperty(handover.HandoverId, App.UserId);
            var warranties = App.After.GetWarranties(propertyId).Count;
            var inspections = App.After.GetInspections(propertyId: propertyId).Count;
            App.Audit.Log("REGISTER", FeatureCode, "HANDOVER", handover.HandoverId, handover.HandoverNo);
            SetStatus($"物件台帳に登録しました。保証 {warranties} 件 / 定期点検 {inspections} 件。");
        });
    }
}
