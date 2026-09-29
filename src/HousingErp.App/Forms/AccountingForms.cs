namespace HousingErp.App.Forms;

/*====================================================================
 * 会計・帳票の画面 (5 事業に共通)
 *==================================================================*/

/// <summary>請求一覧。5 事業の請求をまとめて見る。</summary>
public sealed class InvoiceForm : ListFormBase
{
    private readonly ComboBox _segment;
    private readonly ComboBox _status;
    private readonly DateTimePicker _from;
    private readonly TextBox _keyword;

    public InvoiceForm() : base("INVOICE", "請求一覧")
    {
        AddButton("明細を見る", (_, _) => ShowDetail());
        AddButton("入金を登録", (_, _) => Receive(), requireEdit: true);
        AddButton("取消", (_, _) => CancelInvoice(), requireEdit: true);
        AddStandardButtons();

        _segment = AddFilterCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.ShortName)), 130);
        _status = AddFilterCombo("状態", Ui.Choices(Codes.InvoiceStatuses));
        _from = AddFilterDate("請求日 〜", DateTime.Today.AddMonths(-3));
        _keyword = AddFilterText("件名・取引先");

        AddColumn("請求番号", nameof(Invoice.InvoiceNo), 130);
        AddDateColumn("請求日", nameof(Invoice.InvoiceDate));
        AddColumn("事業", nameof(Invoice.SegmentName), 160);
        AddColumn("発生元", nameof(Invoice.SourceTypeName), 100);
        AddColumn("請求先", nameof(Invoice.PartnerName), 170);
        AddColumn("件名", nameof(Invoice.Subject), 330);
        AddMoneyColumn("税抜", nameof(Invoice.SubTotal));
        AddMoneyColumn("消費税", nameof(Invoice.TaxAmount), 90);
        AddMoneyColumn("請求額", nameof(Invoice.TotalAmount), 120);
        AddMoneyColumn("入金額", nameof(Invoice.ReceivedAmount), 110);
        AddMoneyColumn("未入金", nameof(Invoice.UnpaidAmount), 110);
        AddDateColumn("支払期日", nameof(Invoice.DueDate));
        AddColumn("状態", nameof(Invoice.StatusName), 90);
    }

    protected override void LoadData()
    {
        var rows = App.Invoices.Search(Value(_segment), Value(_status), null, null,
                                       Value(_from), null, Value(_keyword));
        Bind(rows, $"請求額 {rows.Sum(r => r.TotalAmount):N0} 円 / 未入金 {rows.Sum(r => r.UnpaidAmount):N0} 円");
    }

    protected override void AfterBind() => HighlightRows<Invoice>(i => i.IsOverdue);

    protected override void OnEditSelected() => ShowDetail();

    private void ShowDetail()
    {
        var invoice = RequireSelection<Invoice>();
        if (invoice is null) return;

        var full = App.Invoices.Get(invoice.InvoiceId);
        if (full is null) return;

        var taxes = App.Master.GetTaxClasses().ToDictionary(t => t.TaxClassId, t => t.TaxClassName);
        var lines = string.Join("\n", full.Lines.Select(l =>
            $"  {l.ItemName,-30} {l.Quantity,6:0.##} {l.UnitName,-3} {l.Amount,12:N0} 円  " +
            $"({(l.TaxClassId.HasValue ? taxes[l.TaxClassId.Value] : "")} 税額 {l.TaxAmount:N0} 円)"));

        Ui.Info(this,
            $"{full.InvoiceNo}  {full.Subject}\n請求先 : {full.PartnerName}\n" +
            $"請求日 {full.InvoiceDate:yyyy/MM/dd} / 支払期日 {full.DueDate:yyyy/MM/dd}\n\n{lines}\n\n" +
            $"  税抜合計 {full.SubTotal:N0} 円 / 消費税 {full.TaxAmount:N0} 円 / 請求額 {full.TotalAmount:N0} 円\n" +
            $"  入金 {full.ReceivedAmount:N0} 円 / 未入金 {full.UnpaidAmount:N0} 円");
    }

    private void Receive()
    {
        var invoice = RequireSelection<Invoice>();
        if (invoice is null || !RequireEdit()) return;

        if (invoice.UnpaidAmount <= 0)
        {
            Ui.Warn(this, "この請求は入金済です。");
            return;
        }

        var dialog = new EditDialog($"入金の登録 ({invoice.InvoiceNo})", 540);
        dialog.AddReadOnly("請求先", invoice.PartnerName);
        dialog.AddReadOnly("未入金額", $"{invoice.UnpaidAmount:N0} 円");
        var date = dialog.AddDate("入金日", DateTime.Today);
        var amount = dialog.AddNumber("入金額", invoice.UnpaidAmount);
        var method = dialog.AddCombo("入金方法", Ui.Choices(Codes.PaymentMethods, null), "TRANSFER");
        var payer = dialog.AddText("振込名義", invoice.PartnerName, 100);
        var bank = dialog.AddText("金融機関", "");

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            var receiptId = App.Receipts.Create(new Receipt
            {
                ReceiptDate = date.Value.Date,
                PartnerId = invoice.PartnerId,
                PayerName = EditDialog.TextOf(payer),
                Amount = amount.Value,
                Method = EditDialog.CodeOf(method),
                BankName = EditDialog.TextOf(bank),
                SegmentCode = invoice.SegmentCode,
            }, new[] { (invoice.InvoiceId, Math.Min(amount.Value, invoice.UnpaidAmount)) }, App.UserId);

            App.Audit.Log("RECEIPT", FeatureCode, "INVOICE", invoice.InvoiceId, $"入金 {receiptId}");
        }, $"{amount.Value:N0} 円の入金を登録しました。");
    }

    private void CancelInvoice()
    {
        var invoice = RequireSelection<Invoice>();
        if (invoice is null || !RequireEdit()) return;

        if (!Ui.Confirm(this, $"{invoice.InvoiceNo} を取り消します。売上の仕訳も取消になります。")) return;

        Run(() =>
        {
            App.Invoices.Cancel(invoice.InvoiceId);
            App.Audit.Log("CANCEL", FeatureCode, "INVOICE", invoice.InvoiceId, invoice.InvoiceNo);
        }, "請求を取り消しました。");
    }
}

/// <summary>入金と消込。滞納一覧もここから確認する。</summary>
public sealed class ReceiptForm : ListFormBase
{
    private readonly ComboBox _segment;
    private readonly DateTimePicker _from;
    private bool _arrearsMode;

    public ReceiptForm() : base("RECEIPT", "入金・消込")
    {
        AddButton("入金を登録", (_, _) => RegisterReceipt(), requireEdit: true);
        AddButton("消込内容", (_, _) => ShowDetails());
        AddButton("入金の取消", (_, _) => CancelReceipt(), requireEdit: true);
        AddButton("滞納一覧の表示切替", (_, _) => ToggleArrears());
        AddStandardButtons();

        _segment = AddFilterCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.ShortName)), 130);
        _from = AddFilterDate("入金日 〜", DateTime.Today.AddMonths(-3));

        BuildReceiptColumns();
    }

    private void BuildReceiptColumns()
    {
        Grid.Columns.Clear();
        AddColumn("入金番号", nameof(Receipt.ReceiptNo), 130);
        AddDateColumn("入金日", nameof(Receipt.ReceiptDate));
        AddColumn("取引先", nameof(Receipt.PartnerName), 190);
        AddColumn("振込名義", nameof(Receipt.PayerName), 170);
        AddMoneyColumn("入金額", nameof(Receipt.Amount), 120);
        AddMoneyColumn("消込済", nameof(Receipt.AppliedAmount), 120);
        AddMoneyColumn("未消込", nameof(Receipt.UnappliedAmount), 120);
        AddColumn("入金方法", nameof(Receipt.MethodName), 90);
        AddColumn("金融機関", nameof(Receipt.BankName), 150);
    }

    private void BuildArrearsColumns()
    {
        Grid.Columns.Clear();
        AddColumn("請求番号", nameof(ArrearsRow.InvoiceNo), 130);
        AddColumn("事業", nameof(ArrearsRow.SegmentName), 160);
        AddColumn("取引先", nameof(ArrearsRow.PartnerName), 190);
        AddColumn("対象年月", nameof(ArrearsRow.BillingYm), 90);
        AddColumn("件名", nameof(ArrearsRow.Subject), 330);
        AddMoneyColumn("請求額", nameof(ArrearsRow.TotalAmount), 120);
        AddMoneyColumn("入金額", nameof(ArrearsRow.ReceivedAmount), 110);
        AddMoneyColumn("未入金", nameof(ArrearsRow.UnpaidAmount), 120);
        AddDateColumn("支払期日", nameof(ArrearsRow.DueDate));
        AddColumn("超過日数", nameof(ArrearsRow.OverdueDays), 90, alignRight: true);
    }

    private void ToggleArrears()
    {
        _arrearsMode = !_arrearsMode;
        if (_arrearsMode) BuildArrearsColumns(); else BuildReceiptColumns();
        SafeReload();
    }

    protected override void LoadData()
    {
        if (_arrearsMode)
        {
            var arrears = App.Invoices.GetArrears(Value(_segment));
            Bind(arrears, $"滞納合計 {arrears.Sum(a => a.UnpaidAmount):N0} 円");
            return;
        }

        var rows = App.Receipts.Search(Value(_from), null, null, Value(_segment));
        Bind(rows, $"入金合計 {rows.Sum(r => r.Amount):N0} 円 / 未消込 {rows.Sum(r => r.UnappliedAmount):N0} 円");
    }

    protected override void AfterBind()
    {
        if (_arrearsMode) HighlightRows<ArrearsRow>(a => a.OverdueDays > 30);
        else HighlightRows<Receipt>(r => r.UnappliedAmount > 0);
    }

    /// <summary>入金を登録する。請求を選ばない場合は、古い請求から自動で消し込む。</summary>
    private void RegisterReceipt()
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog("入金の登録", 560);
        var partner = dialog.AddPicker("取引先", App.Master.GetPartners(), p => p.PartnerId, null, allowEmpty: false);
        var date = dialog.AddDate("入金日", DateTime.Today);
        var amount = dialog.AddNumber("入金額", 0);
        var method = dialog.AddCombo("入金方法", Ui.Choices(Codes.PaymentMethods, null), "TRANSFER");
        var payer = dialog.AddText("振込名義", "", 100);
        var bank = dialog.AddText("金融機関", "");
        var segment = dialog.AddCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.SegmentName)), null);
        dialog.AddReadOnly("", "請求を指定しない場合、その取引先の期日が古い請求から順に消し込みます。");

        dialog.Validate(() => partner.SelectedItem is Partner ? null : "取引先を選んでください。");
        dialog.Validate(() => amount.Value > 0 ? null : "入金額を入力してください。");

        if (!dialog.Ask(this)) return;

        var target = EditDialog.ItemOf<Partner>(partner)!;

        Run(() =>
        {
            var receiptId = App.Receipts.Create(new Receipt
            {
                ReceiptDate = date.Value.Date,
                PartnerId = target.PartnerId,
                PayerName = EditDialog.TextOf(payer) ?? target.PartnerName,
                Amount = amount.Value,
                Method = EditDialog.CodeOf(method),
                BankName = EditDialog.TextOf(bank),
                SegmentCode = string.IsNullOrEmpty(EditDialog.CodeOf(segment)) ? null : EditDialog.CodeOf(segment),
            }, applications: null, createdBy: App.UserId);

            var details = App.Receipts.GetDetails(receiptId);
            App.Audit.Log("RECEIPT", FeatureCode, "RECEIPT", receiptId, $"{amount.Value:N0} 円");
            SetStatus($"入金を登録し、{details.Count} 件の請求へ消し込みました " +
                      $"(消込額 {details.Sum(d => d.AppliedAmount):N0} 円)。");
        });
    }

    private void ShowDetails()
    {
        if (_arrearsMode)
        {
            Ui.Info(this, "滞納一覧の表示中です。入金一覧に切り替えてから選んでください。");
            return;
        }

        var receipt = RequireSelection<Receipt>();
        if (receipt is null) return;

        var details = App.Receipts.GetDetails(receipt.ReceiptId);
        var text = details.Count == 0
            ? "  (消込先がありません。未消込のままです)"
            : string.Join("\n", details.Select(d => $"  {d.InvoiceNo}  {d.AppliedAmount,12:N0} 円"));

        Ui.Info(this, $"{receipt.ReceiptNo} / {receipt.PartnerName}\n入金額 {receipt.Amount:N0} 円\n\n{text}");
    }

    private void CancelReceipt()
    {
        var receipt = RequireSelection<Receipt>();
        if (receipt is null || !RequireEdit()) return;

        if (!Ui.Confirm(this, $"{receipt.ReceiptNo} ({receipt.Amount:N0} 円) を取り消します。\n消込も戻され、請求は未入金に戻ります。")) return;

        Run(() =>
        {
            App.Receipts.Cancel(receipt.ReceiptId);
            App.Audit.Log("CANCEL", FeatureCode, "RECEIPT", receipt.ReceiptId, receipt.ReceiptNo);
        }, "入金を取り消しました。");
    }
}

/// <summary>支払管理。買掛金の一覧と支払の消込。</summary>
public sealed class PayableForm : ListFormBase
{
    private readonly ComboBox _segment;
    private readonly CheckBox _unpaidOnly;
    private readonly DateTimePicker _dueTo;

    public PayableForm() : base("PAYABLE", "支払管理")
    {
        AddButton("支払を登録", (_, _) => Pay(), requireEdit: true);
        AddButton("支払履歴", (_, _) => ShowPayments());
        AddStandardButtons();

        _segment = AddFilterCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.ShortName)), 130);
        _unpaidOnly = AddFilterCheck("未払のみ", true);
        _dueTo = AddFilterDate("支払期日 〜", DateTime.Today.AddMonths(2));

        AddColumn("債務番号", nameof(Payable.PayableNo), 130);
        AddDateColumn("計上日", nameof(Payable.PayableDate));
        AddColumn("支払先", nameof(Payable.PartnerName), 200);
        AddColumn("件名", nameof(Payable.Subject), 330);
        AddMoneyColumn("税抜", nameof(Payable.Amount));
        AddMoneyColumn("消費税", nameof(Payable.TaxAmount), 90);
        AddMoneyColumn("支払額", nameof(Payable.TotalAmount), 120);
        AddMoneyColumn("支払済", nameof(Payable.PaidAmount), 110);
        AddMoneyColumn("未払", nameof(Payable.UnpaidAmount), 110);
        AddDateColumn("支払期日", nameof(Payable.DueDate));
        AddColumn("状態", nameof(Payable.StatusName), 90);
    }

    protected override void LoadData()
    {
        var rows = App.Payables.Search(Value(_segment), null, _unpaidOnly.Checked, Value(_dueTo));
        Bind(rows, $"未払合計 {rows.Sum(r => r.UnpaidAmount):N0} 円");
    }

    protected override void AfterBind() =>
        HighlightRows<Payable>(p => p.UnpaidAmount > 0 && p.DueDate.HasValue && p.DueDate.Value < DateTime.Today);

    /// <summary>選んだ取引先の未払をまとめて支払う。</summary>
    private void Pay()
    {
        var payable = RequireSelection<Payable>();
        if (payable is null || !RequireEdit()) return;

        var open = App.Payables.Search(null, payable.PartnerId, unpaidOnly: true);
        var total = open.Sum(p => p.UnpaidAmount);

        var dialog = new EditDialog($"支払の登録 ({payable.PartnerName})", 540);
        dialog.AddReadOnly("未払件数", $"{open.Count} 件");
        dialog.AddReadOnly("未払合計", $"{total:N0} 円");
        var date = dialog.AddDate("支払日", DateTime.Today);
        var amount = dialog.AddNumber("支払額", total);
        var method = dialog.AddCombo("支払方法", Ui.Choices(Codes.PaymentMethods, null), "TRANSFER");
        var remarks = dialog.AddText("摘要", "");
        dialog.AddReadOnly("", "支払期日の古い債務から順に消し込みます。");

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            var paymentId = App.Payables.Pay(new Payment
            {
                PaymentDate = date.Value.Date,
                PartnerId = payable.PartnerId,
                Amount = amount.Value,
                Method = EditDialog.CodeOf(method),
                Remarks = EditDialog.TextOf(remarks),
            }, open.Select(p => p.PayableId), App.UserId);

            App.Audit.Log("PAYMENT", FeatureCode, "PAYABLE", paymentId, $"{amount.Value:N0} 円");
        }, $"{amount.Value:N0} 円の支払を登録しました。");
    }

    private void ShowPayments()
    {
        var rows = App.Payables.SearchPayments(DateTime.Today.AddMonths(-6), DateTime.Today);
        var text = rows.Count == 0
            ? "  (直近 6 か月の支払はありません)"
            : string.Join("\n", rows.Take(30).Select(p =>
                $"  {p.PaymentDate:yyyy/MM/dd}  {p.PartnerName,-24} {p.Amount,14:N0} 円  {p.MethodName}"));

        Ui.Info(this, $"直近の支払 (最大 30 件)\n\n{text}");
    }
}

/// <summary>仕訳。請求・入金・原価計上から自動で作られたものを確認する。</summary>
public sealed class JournalForm : ListFormBase
{
    private readonly ComboBox _segment;
    private readonly DateTimePicker _from;
    private readonly TextBox _keyword;

    public JournalForm() : base("JOURNAL", "仕訳")
    {
        AddButton("仕訳明細", (_, _) => ShowLines());
        AddButton("試算表", (_, _) => ShowTrialBalance());
        AddStandardButtons();

        _segment = AddFilterCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.ShortName)), 130);
        _from = AddFilterDate("起票日 〜", DateTime.Today.AddMonths(-3));
        _keyword = AddFilterText("摘要");

        AddColumn("仕訳番号", nameof(Journal.JournalNo), 130);
        AddDateColumn("起票日", nameof(Journal.JournalDate));
        AddColumn("事業", nameof(Journal.SegmentCode), 60);
        AddColumn("発生元", nameof(Journal.SourceType), 90);
        AddColumn("摘要", nameof(Journal.Summary), 460);
        AddMoneyColumn("金額", nameof(Journal.TotalAmount), 130);
        AddColumn("状態", nameof(Journal.Status), 80);
    }

    protected override void LoadData()
    {
        var rows = App.Journals.Search(Value(_from), null, Value(_segment), Value(_keyword));
        Bind(rows, $"仕訳金額合計 {rows.Where(r => r.Status == "FIXED").Sum(r => r.TotalAmount):N0} 円");
    }

    protected override void OnEditSelected() => ShowLines();

    private void ShowLines()
    {
        var journal = RequireSelection<Journal>();
        if (journal is null) return;

        var lines = App.Journals.GetLines(journal.JournalId);
        var text = string.Join("\n", lines.Select(l =>
            $"  {l.DebitCreditName}  {l.AccountCode} {l.AccountName,-16} {l.Amount,14:N0} 円  {l.Note}".TrimEnd()));

        var debit = lines.Where(l => l.DebitCredit == "D").Sum(l => l.Amount);
        var credit = lines.Where(l => l.DebitCredit == "C").Sum(l => l.Amount);

        Ui.Info(this,
            $"{journal.JournalNo}  {journal.JournalDate:yyyy/MM/dd}\n{journal.Summary}\n\n{text}\n\n" +
            $"  借方合計 {debit:N0} 円 / 貸方合計 {credit:N0} 円 " +
            (debit == credit ? "(貸借一致)" : "(不一致)"));
    }

    private void ShowTrialBalance()
    {
        var from = Value(_from) ?? DateTime.Today.AddMonths(-3);
        var rows = App.Journals.TrialBalance(from, DateTime.Today.AddYears(1), Value(_segment));

        var text = rows.Count == 0
            ? "  (対象の仕訳がありません)"
            : string.Join("\n", rows.Select(r =>
                $"  {r.AccountCode} {r.AccountName,-16} 借方 {r.Debit,14:N0} 円  貸方 {r.Credit,14:N0} 円"));

        Ui.Info(this,
            $"試算表 ({from:yyyy/MM/dd} 〜)\n\n{text}\n\n" +
            $"  借方合計 {rows.Sum(r => r.Debit):N0} 円 / 貸方合計 {rows.Sum(r => r.Credit):N0} 円");
    }
}

/// <summary>帳票・分析。事業横断の集計を並べる。</summary>
public sealed class ReportForm : ListFormBase
{
    private readonly ComboBox _report;

    public ReportForm() : base("REPORT", "帳票・分析")
    {
        AddStandardButtons();

        _report = AddFilterCombo("帳票", new List<Ui.Choice>
        {
            new("SEGMENT", "セグメント別 売上・原価"),
            new("MONTHLY", "月次売上推移 (事業別)"),
            new("LOT", "戸建 区画別採算"),
            new("RENTAL", "賃貸 物件別稼働"),
            new("CARE", "施設別入居率"),
            new("DEV", "開発プロジェクト 投資消化"),
            new("ARREARS", "滞納一覧"),
        }, 260);
    }

    protected override void LoadData()
    {
        switch (Value(_report))
        {
            case "MONTHLY": LoadMonthly(); break;
            case "LOT": LoadLotProfit(); break;
            case "RENTAL": LoadRental(); break;
            case "CARE": LoadCare(); break;
            case "DEV": LoadDev(); break;
            case "ARREARS": LoadArrears(); break;
            default: LoadSegment(); break;
        }
    }

    private void LoadSegment()
    {
        Grid.Columns.Clear();
        AddColumn("事業", nameof(SegmentPl.SegmentName), 220);
        AddMoneyColumn("売上 (税抜)", nameof(SegmentPl.SalesAmount), 150);
        AddMoneyColumn("原価", nameof(SegmentPl.CostAmount), 150);
        AddMoneyColumn("差引", nameof(SegmentPl.GrossProfit), 150);
        AddColumn("差引率(%)", nameof(SegmentPl.ProfitRate), 90, "#,##0.0", alignRight: true);
        AddColumn("請求件数", nameof(SegmentPl.InvoiceCount), 90, alignRight: true);
        AddMoneyColumn("未入金", nameof(SegmentPl.UnpaidAmount), 140);

        var rows = App.Dashboard.GetSegmentPl();
        Bind(rows, "売上は請求ベース、原価は発生ベースの累計です (開発中の投資は原価として先行します)");
    }

    private void LoadMonthly()
    {
        Grid.Columns.Clear();
        AddColumn("年月", "BillingMonth", 100);
        AddColumn("事業", "SegmentName", 220);
        AddMoneyColumn("売上 (税抜)", "Amount", 160);

        var rows = App.Dashboard.MonthlySales()
            .Select(r => new { BillingMonth = r.BillingMonth, SegmentName = r.SegmentName, Amount = r.Amount })
            .ToList();
        Bind(rows, $"合計 {rows.Sum(r => r.Amount):N0} 円");
    }

    private void LoadLotProfit()
    {
        Grid.Columns.Clear();
        AddColumn("区画番号", nameof(LotProfit.LotNo), 130);
        AddColumn("区画名", nameof(LotProfit.LotName), 240);
        AddColumn("分譲地", nameof(LotProfit.SubdivisionName), 180);
        AddColumn("状態", nameof(LotProfit.StatusName), 90);
        AddMoneyColumn("契約金額", nameof(LotProfit.ContractAmount), 130);
        AddMoneyColumn("土地原価", nameof(LotProfit.LandCost), 130);
        AddMoneyColumn("実際原価", nameof(LotProfit.ActualCost), 130);
        AddMoneyColumn("粗利", nameof(LotProfit.GrossProfit), 130);
        AddColumn("粗利率(%)", nameof(LotProfit.ProfitRate), 90, "#,##0.0", alignRight: true);

        var rows = App.Housing.GetLotProfits();
        Bind(rows, $"契約済の粗利合計 {rows.Where(r => r.ContractAmount > 0).Sum(r => r.GrossProfit):N0} 円");
    }

    private void LoadRental()
    {
        Grid.Columns.Clear();
        AddColumn("建物コード", nameof(RentalOccupancy.BuildingCode), 110);
        AddColumn("建物名", nameof(RentalOccupancy.BuildingName), 260);
        AddColumn("戸数", nameof(RentalOccupancy.RoomCount), 70, alignRight: true);
        AddColumn("入居", nameof(RentalOccupancy.OccupiedCount), 70, alignRight: true);
        AddColumn("空室", nameof(RentalOccupancy.VacantCount), 70, alignRight: true);
        AddColumn("入居率(%)", nameof(RentalOccupancy.OccupancyRate), 90, "#,##0.0", alignRight: true);
        AddMoneyColumn("月額賃料", nameof(RentalOccupancy.MonthlyRentTotal), 140);
        AddMoneyColumn("満室想定", nameof(RentalOccupancy.PotentialRentTotal), 140);
        AddMoneyColumn("空室損", nameof(RentalOccupancy.VacancyLoss), 130);

        var rows = App.Rental.GetOccupancy();
        Bind(rows, $"空室損合計 {rows.Sum(r => r.VacancyLoss):N0} 円/月");
    }

    private void LoadCare()
    {
        Grid.Columns.Clear();
        AddColumn("施設コード", nameof(CareOccupancy.FacilityCode), 110);
        AddColumn("施設名", nameof(CareOccupancy.FacilityName), 300);
        AddColumn("種別", nameof(CareOccupancy.FacilityTypeName), 230);
        AddColumn("定員", nameof(CareOccupancy.Capacity), 70, alignRight: true);
        AddColumn("居室数", nameof(CareOccupancy.RoomCount), 80, alignRight: true);
        AddColumn("入居", nameof(CareOccupancy.OccupiedCount), 70, alignRight: true);
        AddColumn("入居率(%)", nameof(CareOccupancy.OccupancyRate), 90, "#,##0.0", alignRight: true);
        AddColumn("職員数", nameof(CareOccupancy.StaffCount), 80, alignRight: true);

        Bind(App.Care.GetOccupancy());
    }

    private void LoadDev()
    {
        Grid.Columns.Clear();
        AddColumn("プロジェクト番号", nameof(DevProjectCost.ProjectNo), 150);
        AddColumn("プロジェクト名", nameof(DevProjectCost.ProjectName), 280);
        AddColumn("状態", nameof(DevProjectCost.StatusName), 100);
        AddMoneyColumn("総投資額", nameof(DevProjectCost.TotalInvestment), 150);
        AddMoneyColumn("実際原価", nameof(DevProjectCost.ActualCost), 150);
        AddColumn("消化率(%)", nameof(DevProjectCost.CostRate), 90, "#,##0.0", alignRight: true);
        AddMoneyColumn("調達額", nameof(DevProjectCost.FundingAmount), 150);
        AddMoneyColumn("年換算賃料", nameof(DevProjectCost.AnnualRent), 150);
        AddMoneyColumn("目標NOI", nameof(DevProjectCost.TargetNoi), 140);

        Bind(App.Development.GetProjectCosts());
    }

    private void LoadArrears()
    {
        Grid.Columns.Clear();
        AddColumn("請求番号", nameof(ArrearsRow.InvoiceNo), 130);
        AddColumn("事業", nameof(ArrearsRow.SegmentName), 170);
        AddColumn("取引先", nameof(ArrearsRow.PartnerName), 190);
        AddColumn("件名", nameof(ArrearsRow.Subject), 330);
        AddMoneyColumn("未入金", nameof(ArrearsRow.UnpaidAmount), 130);
        AddDateColumn("支払期日", nameof(ArrearsRow.DueDate));
        AddColumn("超過日数", nameof(ArrearsRow.OverdueDays), 90, alignRight: true);

        var rows = App.Invoices.GetArrears();
        Bind(rows, $"滞納合計 {rows.Sum(r => r.UnpaidAmount):N0} 円");
    }
}
