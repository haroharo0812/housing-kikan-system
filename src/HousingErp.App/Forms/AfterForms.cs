namespace HousingErp.App.Forms;

/*====================================================================
 * ⑤ アフター定期メンテナンス事業の画面
 *==================================================================*/

/// <summary>引渡し物件台帳。保証と点検の起点になる。</summary>
public sealed class PropertyForm : ListFormBase
{
    private readonly TextBox _keyword;

    public PropertyForm() : base("PROPERTY", "引渡し物件台帳")
    {
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("保証を確認", (_, _) => ShowWarranties());
        AddButton("点検予定を作成", (_, _) => GenerateSchedule(), requireEdit: true);
        AddButton("点検予定の一括作成", (_, _) => GenerateAll(), requireEdit: true);
        AddStandardButtons();

        _keyword = AddFilterText("物件名・所有者", 220);

        AddColumn("物件番号", nameof(DeliveredProperty.PropertyNo), 120);
        AddColumn("物件名", nameof(DeliveredProperty.PropertyName), 220);
        AddColumn("所在地", nameof(DeliveredProperty.Address), 240);
        AddColumn("所有者", nameof(DeliveredProperty.OwnerName), 140);
        AddColumn("連絡先", nameof(DeliveredProperty.OwnerTel), 120);
        AddDateColumn("引渡日", nameof(DeliveredProperty.DeliveryDate));
        AddColumn("経過", nameof(DeliveredProperty.ElapsedDisplay), 90);
        AddColumn("間取り", nameof(DeliveredProperty.FloorPlan), 70);
        AddColumn("建物(m2)", nameof(DeliveredProperty.BuildingArea), 90, "#,##0.00", alignRight: true);
        AddColumn("メンテ契約", nameof(DeliveredProperty.IsUnderContract), 90);
        AddMoneyColumn("年間メンテ料", nameof(DeliveredProperty.MaintenanceFee), 120);
        AddColumn("未対応の不具合", nameof(DeliveredProperty.OpenDefectCount), 120, alignRight: true);
        AddDateColumn("次回点検", nameof(DeliveredProperty.NextInspectionDate));
        AddColumn("アフター担当", nameof(DeliveredProperty.ChargeUserName), 110);
    }

    protected override void LoadData()
    {
        var rows = App.After.GetProperties(Value(_keyword));
        Bind(rows, $"メンテナンス契約 {rows.Count(r => r.IsUnderContract)} 件 / 未対応の不具合 {rows.Sum(r => r.OpenDefectCount)} 件");
    }

    protected override void AfterBind() => HighlightRows<DeliveredProperty>(p => p.OpenDefectCount > 0);

    protected override void OnEditSelected()
    {
        var property = RequireSelection<DeliveredProperty>();
        if (property is null || !RequireEdit()) return;

        var dialog = new EditDialog($"物件の編集 ({property.PropertyNo})", 560);
        var name = dialog.AddText("物件名", property.PropertyName, 100, required: true);
        var address = dialog.AddText("所在地", property.Address);
        var owner = dialog.AddPicker("所有者", App.Master.GetPartners("CUSTOMER"), p => p.PartnerId,
                                     property.OwnerPartnerId, allowEmpty: false);
        var delivery = dialog.AddDate("引渡日", property.DeliveryDate);
        var area = dialog.AddNumber("建物面積 (m2)", property.BuildingArea, 2);
        var plan = dialog.AddText("間取り", property.FloorPlan, 20);
        var charge = dialog.AddPicker("アフター担当", App.Master.GetUsers(true), u => u.UserId, property.ChargeUserId);
        dialog.AddHeading("メンテナンス契約");
        var underContract = dialog.AddCheck("契約", property.IsUnderContract, "定期メンテナンス契約あり");
        var fee = dialog.AddNumber("年間メンテナンス料", property.MaintenanceFee);
        var remarks = dialog.AddMemo("備考", property.Remarks, 60);

        if (!dialog.Ask(this)) return;

        property.PropertyName = name.Text.Trim();
        property.Address = EditDialog.TextOf(address);
        property.OwnerPartnerId = EditDialog.IdOf<Partner>(owner, p => p.PartnerId) ?? property.OwnerPartnerId;
        property.DeliveryDate = delivery.Value.Date;
        property.BuildingArea = area.Value;
        property.FloorPlan = EditDialog.TextOf(plan);
        property.ChargeUserId = EditDialog.IdOf<User>(charge, u => u.UserId);
        property.IsUnderContract = underContract.Checked;
        property.MaintenanceFee = fee.Value;
        property.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            App.After.SaveProperty(property);
            App.Audit.Log("UPDATE", FeatureCode, "PROPERTY", property.PropertyId, property.PropertyName);
        }, "物件を保存しました。");
    }

    private void ShowWarranties()
    {
        var property = RequireSelection<DeliveredProperty>();
        if (property is null) return;

        var warranties = App.After.GetWarranties(property.PropertyId);
        if (warranties.Count == 0)
        {
            if (Ui.Confirm(this, "保証が登録されていません。標準の保証を作成しますか?"))
            {
                Run(() => App.After.CreateWarranties(property.PropertyId), "保証を作成しました。");
            }
            return;
        }

        var text = string.Join("\n", warranties.Select(w =>
            $"  {w.WarrantyName,-26} {w.StartDate:yyyy/MM/dd} 〜 {w.EndDate:yyyy/MM/dd}  " +
            $"{w.ValidityName}{(w.IsStatutory ? " (法定)" : "")}"));

        Ui.Info(this, $"{property.PropertyName} の保証\n引渡日 {property.DeliveryDate:yyyy/MM/dd} (経過 {property.ElapsedDisplay})\n\n{text}");
    }

    private void GenerateSchedule()
    {
        var property = RequireSelection<DeliveredProperty>();
        if (property is null || !RequireEdit()) return;

        Run(() =>
        {
            var count = App.After.GenerateInspectionSchedule(property.PropertyId);
            App.Audit.Log("SCHEDULE", FeatureCode, "PROPERTY", property.PropertyId, $"{count} 件");
            SetStatus(count == 0 ? "既にすべての点検予定が作成されています。" : $"{count} 件の点検予定を作成しました。");
        });
    }

    private void GenerateAll()
    {
        if (!RequireEdit()) return;
        if (!Ui.Confirm(this, "すべての引渡し物件について、未作成の定期点検予定をまとめて作成します。")) return;

        Run(() =>
        {
            var count = App.After.GenerateAllInspectionSchedules();
            App.Audit.Log("SCHEDULE", FeatureCode, detail: $"一括作成 {count} 件");
            SetStatus($"{count} 件の点検予定を作成しました。");
        });
    }
}

/// <summary>保証の一覧。物件を選ぶとその保証が並ぶ。</summary>
public sealed class WarrantyForm : ListFormBase
{
    private readonly ComboBox _property;

    public WarrantyForm() : base("WARRANTY", "保証")
    {
        AddButton("標準の保証を作成", (_, _) => CreateWarranties(), requireEdit: true);
        AddStandardButtons();

        var properties = App.After.GetProperties()
            .Select(p => new Ui.Choice(p.PropertyId.ToString(), $"{p.PropertyNo} {p.PropertyName}")).ToList();
        _property = AddFilterCombo("物件", properties, 320);

        AddColumn("保証種別", nameof(Warranty.WarrantyName), 260);
        AddDateColumn("開始日", nameof(Warranty.StartDate));
        AddDateColumn("満了日", nameof(Warranty.EndDate));
        AddColumn("残日数", nameof(Warranty.RemainingDays), 80, alignRight: true);
        AddColumn("有効性", nameof(Warranty.ValidityName), 90);
        AddColumn("法定保証", nameof(Warranty.IsStatutory), 80);
        AddColumn("保証書番号", nameof(Warranty.CertificateNo), 200);
        AddColumn("保険法人", nameof(Warranty.InsurerName), 180);
    }

    protected override void LoadData()
    {
        if (!int.TryParse(Value(_property), out var propertyId))
        {
            Bind(new List<Warranty>(), "物件を選んでください。");
            return;
        }

        var rows = App.After.GetWarranties(propertyId);
        Bind(rows, $"有効 {rows.Count(r => r.IsValid)} / {rows.Count} 件");
    }

    protected override void AfterBind() => HighlightRows<Warranty>(w => !w.IsValid);

    private void CreateWarranties()
    {
        if (!RequireEdit()) return;
        if (!int.TryParse(Value(_property), out var propertyId))
        {
            Ui.Warn(this, "物件を選んでください。");
            return;
        }

        Run(() =>
        {
            var count = App.After.CreateWarranties(propertyId);
            SetStatus(count == 0 ? "既に保証が登録されています。" : $"{count} 件の保証を作成しました。");
        });
    }
}

/// <summary>定期点検。予定から実施記録までを扱う。</summary>
public sealed class InspectionForm : ListFormBase
{
    private readonly ComboBox _status;
    private readonly DateTimePicker _to;
    private readonly CheckBox _overdueOnly;

    public InspectionForm() : base("INSPECTION", "定期点検")
    {
        AddButton("日程調整", (_, _) => SetContacted(), requireEdit: true);
        AddButton("点検を実施", (_, _) => Complete(), requireEdit: true);
        AddButton("点検結果を見る", (_, _) => ShowResult());
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.InspectionStatuses));
        _to = AddFilterDate("予定日 〜", DateTime.Today.AddMonths(3));
        _overdueOnly = AddFilterCheck("期日超過のみ");

        AddColumn("点検番号", nameof(Inspection.InspectionNo), 200);
        AddColumn("点検種別", nameof(Inspection.PlanName), 100);
        AddDateColumn("予定日", nameof(Inspection.ScheduledDate));
        AddDateColumn("実施日", nameof(Inspection.ActualDate));
        AddColumn("経過日数", nameof(Inspection.ElapsedDays), 80, alignRight: true);
        AddColumn("物件", nameof(Inspection.PropertyName), 200);
        AddColumn("所在地", nameof(Inspection.Address), 220);
        AddColumn("お客様", nameof(Inspection.OwnerName), 130);
        AddColumn("連絡先", nameof(Inspection.OwnerTel), 120);
        AddColumn("指摘件数", nameof(Inspection.DefectFound), 80, alignRight: true);
        AddColumn("状態", nameof(Inspection.StatusName), 100);
        AddColumn("担当", nameof(Inspection.StaffName), 100);
    }

    protected override void LoadData()
    {
        var rows = App.After.GetInspections(Value(_status), null, Value(_to), null, _overdueOnly.Checked);
        Bind(rows, $"期日超過 {rows.Count(r => r.IsOverdue)} 件");
    }

    protected override void AfterBind() => HighlightRows<Inspection>(i => i.IsOverdue);

    protected override void OnEditSelected() => ShowResult();

    private void SetContacted()
    {
        var inspection = RequireSelection<Inspection>();
        if (inspection is null || !RequireEdit()) return;

        var dialog = new EditDialog($"訪問日程の調整 ({inspection.PlanName})", 520);
        dialog.AddReadOnly("物件", inspection.PropertyName);
        dialog.AddReadOnly("お客様", $"{inspection.OwnerName} ({inspection.OwnerTel})");
        var date = dialog.AddDate("訪問予定日", inspection.ScheduledDate);
        var staff = dialog.AddPicker("担当", App.Master.GetUsers(true), u => u.UserId, inspection.StaffUserId ?? App.UserId);

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            App.After.SetContacted(inspection.InspectionId, date.Value.Date,
                                   EditDialog.IdOf<User>(staff, u => u.UserId));
            App.Audit.Log("CONTACT", FeatureCode, "INSPECTION", inspection.InspectionId, inspection.InspectionNo);
        }, "訪問日程を登録しました。");
    }

    private void Complete()
    {
        var inspection = RequireSelection<Inspection>();
        if (inspection is null || !RequireEdit()) return;

        if (inspection.Status == "DONE")
        {
            Ui.Warn(this, "この点検は既に実施済みです。");
            return;
        }

        var dialog = new EditDialog($"点検の実施 ({inspection.PlanName})", 600);
        dialog.AddReadOnly("物件", inspection.PropertyName);
        dialog.AddReadOnly("お客様", inspection.OwnerName);
        var date = dialog.AddDate("実施日", DateTime.Today);
        var staff = dialog.AddPicker("点検担当", App.Master.GetUsers(true), u => u.UserId,
                                     inspection.StaffUserId ?? App.UserId, allowEmpty: false);

        dialog.AddHeading("点検項目 (チェックを外した項目は「要是正」になります)");
        var checks = new List<(string Part, CheckBox Box, TextBox Note)>();
        foreach (var part in AfterService.StandardCheckParts)
        {
            var box = dialog.AddCheck(part, true, "異常なし");
            var note = dialog.AddText($"　{part} 所見", "");
            checks.Add((part, box, note));
        }

        var summary = dialog.AddMemo("総評", "", 60);

        if (!dialog.Ask(this)) return;

        var items = checks.Select((c, i) => new InspectionItem
        {
            LineNumber = i + 1,
            PartName = c.Part,
            CheckResult = c.Box.Checked ? "OK" : "NG",
            Note = EditDialog.TextOf(c.Note),
        }).ToList();

        Run(() =>
        {
            var ng = App.After.CompleteInspection(inspection.InspectionId, date.Value.Date,
                                                  EditDialog.IdOf<User>(staff, u => u.UserId) ?? App.UserId,
                                                  items, EditDialog.TextOf(summary), App.UserId);
            App.Audit.Log("INSPECT", FeatureCode, "INSPECTION", inspection.InspectionId, inspection.InspectionNo);
            SetStatus(ng == 0
                ? "点検を実施しました。指摘はありません。"
                : $"点検を実施しました。要是正 {ng} 件。不具合受付から補修を手配してください。");
        });
    }

    private void ShowResult()
    {
        var inspection = RequireSelection<Inspection>();
        if (inspection is null) return;

        var full = App.After.GetInspection(inspection.InspectionId);
        if (full is null) return;

        var items = full.Items.Count == 0
            ? "  (点検項目の記録はありません)"
            : string.Join("\n", full.Items.Select(i =>
                $"  {i.PartName,-14} {i.CheckResultName}  {i.Note}".TrimEnd()));

        Ui.Info(this,
            $"{full.InspectionNo}\n{full.PropertyName} / {full.PlanName}\n" +
            $"予定 {full.ScheduledDate:yyyy/MM/dd} / 実施 {full.ActualDate:yyyy/MM/dd}\n\n{items}\n\n総評 : {full.ResultSummary}");
    }
}

/// <summary>不具合受付。保証範囲内かどうかで無償・有償が決まる。</summary>
public sealed class DefectForm : ListFormBase
{
    private readonly ComboBox _status;
    private readonly CheckBox _openOnly;
    private readonly TextBox _keyword;

    public DefectForm() : base("DEFECT", "不具合受付")
    {
        AddButton("新規受付", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("補修工事を起票", (_, _) => CreateRepair(), requireEdit: true);
        AddButton("完了にする", (_, _) => Close(), requireEdit: true);
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.DefectStatuses));
        _openOnly = AddFilterCheck("未完了のみ", true);
        _keyword = AddFilterText("内容・物件");

        AddColumn("受付番号", nameof(Defect.DefectNo), 200);
        AddDateColumn("受付日", nameof(Defect.ReceivedDate));
        AddColumn("受付方法", nameof(Defect.ReceiveTypeName), 90);
        AddColumn("物件", nameof(Defect.PropertyName), 190);
        AddColumn("お客様", nameof(Defect.OwnerName), 130);
        AddColumn("部位", nameof(Defect.PartName), 110);
        AddColumn("内容", nameof(Defect.Description), 340);
        AddColumn("緊急度", nameof(Defect.SeverityName), 70);
        AddColumn("費用区分", nameof(Defect.ChargeName), 110);
        AddColumn("保証", nameof(Defect.WarrantyName), 180);
        AddDateColumn("対応期限", nameof(Defect.DueDate));
        AddColumn("状態", nameof(Defect.StatusName), 90);
        AddColumn("担当", nameof(Defect.ChargeUserName), 100);
    }

    protected override void LoadData()
    {
        var rows = App.After.GetDefects(Value(_status), null, _openOnly.Checked, Value(_keyword));
        Bind(rows, $"期限超過 {rows.Count(r => r.IsOverdue)} 件");
    }

    protected override void AfterBind() => HighlightRows<Defect>(d => d.IsOverdue);

    protected override void OnNew() => Edit(new Defect
    {
        ReceivedDate = DateTime.Today,
        ReceiveType = "CALL",
        Severity = "MIDDLE",
        Status = "RECEIVED",
        ReceivedBy = App.UserId,
        ChargeUserId = App.UserId,
    });

    protected override void OnEditSelected()
    {
        var defect = RequireSelection<Defect>();
        if (defect is not null) Edit(defect);
    }

    private void Edit(Defect d)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(d.DefectId == 0 ? "不具合の受付" : $"不具合の編集 ({d.DefectNo})", 600);
        var property = dialog.AddPicker("物件", App.After.GetProperties(), p => p.PropertyId,
                                        d.PropertyId == 0 ? null : d.PropertyId, allowEmpty: false);
        var date = dialog.AddDate("受付日", d.ReceivedDate);
        var receiveType = dialog.AddCombo("受付方法", Ui.Choices(Codes.ReceiveTypes, null), d.ReceiveType);
        var part = dialog.AddCombo("部位", new List<Ui.Choice>(
            AfterService.StandardCheckParts.Select(p => new Ui.Choice(p, p))), d.PartName);
        var description = dialog.AddMemo("内容", d.Description, 90);
        var severity = dialog.AddCombo("緊急度", Ui.Choices(Codes.Severities, null), d.Severity);
        dialog.AddHeading("保証の判定 (受付日時点で保証が有効なら無償対応になります)");
        var warranty = dialog.AddPicker("保証種別", App.Master.GetWarrantyTypes(), w => w.WarrantyTypeId, d.WarrantyTypeId);
        dialog.AddHeading("対応");
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.DefectStatuses, null), d.Status);
        var charge = dialog.AddPicker("担当", App.Master.GetUsers(true), u => u.UserId, d.ChargeUserId ?? App.UserId);
        var due = dialog.AddDate("対応期限", d.DueDate ?? DateTime.Today.AddDays(14), allowEmpty: true);
        var remarks = dialog.AddMemo("備考", d.Remarks, 60);

        dialog.Validate(() => property.SelectedItem is DeliveredProperty ? null : "物件を選んでください。");
        dialog.Require("内容", () => !string.IsNullOrWhiteSpace(description.Text));

        if (!dialog.Ask(this)) return;

        d.PropertyId = EditDialog.IdOf<DeliveredProperty>(property, p => p.PropertyId) ?? 0;
        d.ReceivedDate = date.Value.Date;
        d.ReceiveType = EditDialog.CodeOf(receiveType);
        d.PartName = EditDialog.CodeOf(part);
        d.Description = description.Text.Trim();
        d.Severity = EditDialog.CodeOf(severity);
        d.WarrantyTypeId = EditDialog.IdOf<WarrantyType>(warranty, w => w.WarrantyTypeId);
        d.Status = EditDialog.CodeOf(status);
        d.ChargeUserId = EditDialog.IdOf<User>(charge, u => u.UserId);
        d.DueDate = EditDialog.DateOf(due);
        d.Remarks = EditDialog.TextOf(remarks);
        d.ReceivedBy ??= App.UserId;

        Run(() =>
        {
            var id = App.After.RegisterDefect(d);
            App.Audit.Log(d.DefectId == 0 ? "CREATE" : "UPDATE", FeatureCode, "DEFECT", id, d.Description);
            var saved = App.After.GetDefect(id);
            SetStatus(saved is null ? "保存しました。" :
                $"保存しました。費用区分 : {saved.ChargeName} / 対応期限 {saved.DueDate:yyyy/MM/dd}");
        });
    }

    private void CreateRepair()
    {
        var d = RequireSelection<Defect>();
        if (d is null || !RequireEdit()) return;

        var dialog = new EditDialog($"補修工事の起票 ({d.DefectNo})", 580);
        dialog.AddReadOnly("物件", d.PropertyName);
        dialog.AddReadOnly("内容", d.Description);
        dialog.AddReadOnly("費用区分", d.ChargeName);
        var subcon = dialog.AddPicker("施工協力業者", App.Master.GetPartners("SUBCON"), p => p.PartnerId, null);
        var description = dialog.AddMemo("工事内容", $"【{d.PartName}】{d.Description}", 70);
        var planned = dialog.AddDate("施工予定日", DateTime.Today.AddDays(7));
        var chargeable = dialog.AddCheck("有償区分", !d.IsWarranty, "有償工事 (お客様へ請求する)");
        var estimate = dialog.AddNumber("見積金額", 0);
        var billing = dialog.AddNumber("請求予定額 (税抜)", 0);

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            var id = App.After.SaveRepair(new RepairOrder
            {
                DefectId = d.DefectId,
                PropertyId = d.PropertyId,
                OrderDate = DateTime.Today,
                SubconId = EditDialog.IdOf<Partner>(subcon, p => p.PartnerId),
                Description = description.Text.Trim(),
                PlannedDate = planned.Value.Date,
                IsChargeable = chargeable.Checked,
                EstimateAmount = estimate.Value,
                BillingAmount = billing.Value,
                Status = "DRAFT",
                ChargeUserId = App.UserId,
            }, App.UserId);

            App.Audit.Log("CREATE", FeatureCode, "REPAIR", id, d.DefectNo);
        }, "補修工事を起票しました。補修工事の画面から申請してください。");
    }

    private new void Close()
    {
        var d = RequireSelection<Defect>();
        if (d is null || !RequireEdit()) return;

        if (!Ui.Confirm(this, $"{d.DefectNo} を完了にします。")) return;

        Run(() =>
        {
            App.After.CloseDefect(d.DefectId, DateTime.Today);
            App.Audit.Log("CLOSE", FeatureCode, "DEFECT", d.DefectId, d.DefectNo);
        }, "完了にしました。");
    }
}

/// <summary>補修工事。有償なら完了時に請求を起こす。</summary>
public sealed class RepairForm : ListFormBase
{
    private readonly ComboBox _status;
    private readonly CheckBox _openOnly;

    public RepairForm() : base("REPAIR", "補修工事")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("承認申請", (_, _) => Submit(), requireEdit: true);
        AddButton("完了 (有償なら請求)", (_, _) => Complete(), requireEdit: true);
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.RepairStatuses));
        _openOnly = AddFilterCheck("未完了のみ");

        AddColumn("工事番号", nameof(RepairOrder.RepairNo), 120);
        AddDateColumn("依頼日", nameof(RepairOrder.OrderDate));
        AddColumn("物件", nameof(RepairOrder.PropertyName), 190);
        AddColumn("お客様", nameof(RepairOrder.OwnerName), 130);
        AddColumn("工事内容", nameof(RepairOrder.Description), 340);
        AddColumn("協力業者", nameof(RepairOrder.SubconName), 180);
        AddDateColumn("施工予定", nameof(RepairOrder.PlannedDate));
        AddDateColumn("完了日", nameof(RepairOrder.CompletedDate));
        AddColumn("費用区分", nameof(RepairOrder.ChargeName), 110);
        AddMoneyColumn("見積", nameof(RepairOrder.EstimateAmount), 100);
        AddMoneyColumn("原価", nameof(RepairOrder.CostAmount), 100);
        AddMoneyColumn("請求額", nameof(RepairOrder.BillingAmount), 110);
        AddMoneyColumn("粗利", nameof(RepairOrder.GrossProfit), 100);
        AddColumn("状態", nameof(RepairOrder.StatusName), 90);
    }

    protected override void LoadData()
    {
        var rows = App.After.GetRepairs(Value(_status), null, _openOnly.Checked);
        Bind(rows, $"原価合計 {rows.Sum(r => r.CostAmount):N0} 円 / 請求額合計 {rows.Sum(r => r.BillingAmount):N0} 円");
    }

    protected override void AfterBind() => HighlightRows<RepairOrder>(r => r.GrossProfit < 0 && r.Status == "COMPLETED");

    protected override void OnNew() => Edit(new RepairOrder
    {
        OrderDate = DateTime.Today,
        PlannedDate = DateTime.Today.AddDays(7),
        Status = "DRAFT",
        ChargeUserId = App.UserId,
    });

    protected override void OnEditSelected()
    {
        var repair = RequireSelection<RepairOrder>();
        if (repair is not null) Edit(repair);
    }

    private void Edit(RepairOrder ro)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(ro.RepairOrderId == 0 ? "補修工事の登録" : $"補修工事の編集 ({ro.RepairNo})", 580);
        var property = dialog.AddPicker("物件", App.After.GetProperties(), p => p.PropertyId,
                                        ro.PropertyId == 0 ? null : ro.PropertyId, allowEmpty: false);
        var date = dialog.AddDate("依頼日", ro.OrderDate);
        var subcon = dialog.AddPicker("施工協力業者", App.Master.GetPartners("SUBCON"), p => p.PartnerId, ro.SubconId);
        var description = dialog.AddMemo("工事内容", ro.Description, 80);
        var planned = dialog.AddDate("施工予定日", ro.PlannedDate, allowEmpty: true);
        dialog.AddHeading("金額");
        var chargeable = dialog.AddCheck("有償区分", ro.IsChargeable, "有償工事 (お客様へ請求する)");
        var estimate = dialog.AddNumber("見積金額", ro.EstimateAmount);
        var cost = dialog.AddNumber("外注原価", ro.CostAmount);
        var billing = dialog.AddNumber("請求額 (税抜)", ro.BillingAmount);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.RepairStatuses, null), ro.Status);
        var remarks = dialog.AddMemo("備考", ro.Remarks, 60);

        dialog.Validate(() => property.SelectedItem is DeliveredProperty ? null : "物件を選んでください。");
        dialog.Require("工事内容", () => !string.IsNullOrWhiteSpace(description.Text));

        if (!dialog.Ask(this)) return;

        ro.PropertyId = EditDialog.IdOf<DeliveredProperty>(property, p => p.PropertyId) ?? 0;
        ro.OrderDate = date.Value.Date;
        ro.SubconId = EditDialog.IdOf<Partner>(subcon, p => p.PartnerId);
        ro.Description = description.Text.Trim();
        ro.PlannedDate = EditDialog.DateOf(planned);
        ro.IsChargeable = chargeable.Checked;
        ro.EstimateAmount = estimate.Value;
        ro.CostAmount = cost.Value;
        ro.BillingAmount = billing.Value;
        ro.Status = EditDialog.CodeOf(status);
        ro.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.After.SaveRepair(ro, App.UserId);
            App.Audit.Log(ro.RepairOrderId == 0 ? "CREATE" : "UPDATE", FeatureCode, "REPAIR", id, ro.Description);
        }, "補修工事を保存しました。");
    }

    private void Submit()
    {
        var ro = RequireSelection<RepairOrder>();
        if (ro is null || !RequireEdit()) return;

        if (ro.Status is not ("DRAFT" or "PENDING"))
        {
            Ui.Warn(this, "作成中の工事だけが申請できます。");
            return;
        }

        var amount = ro.IsChargeable ? ro.BillingAmount : ro.CostAmount;
        var route = App.Approval.GetRoute("REPAIR", "05", amount);
        var steps = route.Count == 0 ? "(承認ルート未設定)" : string.Join(" → ", route.Select(r => r.StepName));

        if (!Ui.Confirm(this, $"{ro.RepairNo} ({ro.ChargeName} {amount:N0} 円) を申請します。\n\n承認ルート : {steps}")) return;

        Run(() =>
        {
            App.After.SubmitRepair(ro.RepairOrderId, App.UserId);
            App.Audit.Log("SUBMIT", FeatureCode, "REPAIR", ro.RepairOrderId, ro.RepairNo);
        }, $"{ro.RepairNo} を申請しました。");
    }

    private void Complete()
    {
        var ro = RequireSelection<RepairOrder>();
        if (ro is null || !RequireEdit()) return;

        if (ro.Status == "COMPLETED")
        {
            Ui.Warn(this, "この工事は既に完了しています。");
            return;
        }

        var dialog = new EditDialog($"補修工事の完了 ({ro.RepairNo})", 540);
        dialog.AddReadOnly("物件", ro.PropertyName);
        dialog.AddReadOnly("費用区分", ro.ChargeName);
        dialog.AddReadOnly("請求予定額", $"{ro.BillingAmount:N0} 円 (税抜)");
        var date = dialog.AddDate("完了日", DateTime.Today);
        var cost = dialog.AddNumber("確定した外注原価", ro.CostAmount);

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            var invoiceId = App.After.CompleteRepair(ro.RepairOrderId, date.Value.Date, cost.Value, App.UserId);
            App.Audit.Log("COMPLETE", FeatureCode, "REPAIR", ro.RepairOrderId, ro.RepairNo);
            SetStatus(invoiceId.HasValue
                ? $"完了しました。請求 (税抜 {ro.BillingAmount:N0} 円) を作成しました。"
                : "完了しました。無償対応のため請求は作成していません。");
        });
    }
}
