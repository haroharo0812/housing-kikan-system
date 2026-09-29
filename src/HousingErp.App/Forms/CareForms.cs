namespace HousingErp.App.Forms;

/*====================================================================
 * ④ 高齢者施設管理事業の画面
 *==================================================================*/

/// <summary>施設と居室。入居率と人員配置の目安を見る。</summary>
public sealed class CareRoomForm : ListFormBase
{
    private readonly ComboBox _facility;
    private readonly ComboBox _status;

    public CareRoomForm() : base("FACILITY", "施設・居室")
    {
        AddButton("施設の登録", (_, _) => EditFacility(new CareFacility { FacilityType = "SERVICED" }), requireEdit: true);
        AddButton("居室の新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("居室の編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("施設別の入居率", (_, _) => ShowOccupancy());
        AddStandardButtons();

        var facilities = new List<Ui.Choice> { new("", "(すべて)") };
        facilities.AddRange(App.Care.GetFacilities().Select(f => new Ui.Choice(f.FacilityId.ToString(), f.FacilityName)));
        _facility = AddFilterCombo("施設", facilities, 280);
        _status = AddFilterCombo("状態", Ui.Choices(Codes.RoomStatuses));

        AddColumn("施設", nameof(CareRoom.FacilityName), 300);
        AddColumn("居室番号", nameof(CareRoom.RoomNo), 90);
        AddColumn("居室種別", nameof(CareRoom.RoomTypeName), 90);
        AddColumn("階", nameof(CareRoom.FloorNo), 50, alignRight: true);
        AddColumn("面積(m2)", nameof(CareRoom.Area), 90, "#,##0.00", alignRight: true);
        AddMoneyColumn("家賃", nameof(CareRoom.Rent));
        AddMoneyColumn("管理費", nameof(CareRoom.CommonFee), 100);
        AddMoneyColumn("食費", nameof(CareRoom.MealFee), 100);
        AddMoneyColumn("月額合計", nameof(CareRoom.MonthlyTotal));
        AddColumn("状態", nameof(CareRoom.StatusName), 90);
        AddColumn("入居者", nameof(CareRoom.ResidentName), 160);
    }

    protected override void LoadData()
    {
        int? facilityId = int.TryParse(Value(_facility), out var id) ? id : null;
        var rows = App.Care.GetRooms(facilityId, Value(_status));
        var occupied = rows.Count(r => r.Status == "OCCUPIED");
        var rate = rows.Count == 0 ? 0 : 100m * occupied / rows.Count;
        Bind(rows, $"入居 {occupied} / {rows.Count} 室 (入居率 {rate:0.0}%)");
    }

    protected override void AfterBind() => HighlightRows<CareRoom>(r => r.Status == "VACANT");

    protected override void OnNew() => Edit(new CareRoom { RoomType = "SINGLE", Status = "VACANT" });

    protected override void OnEditSelected()
    {
        var room = RequireSelection<CareRoom>();
        if (room is not null) Edit(room);
    }

    private void Edit(CareRoom room)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(room.CareRoomId == 0 ? "居室の登録" : $"居室の編集 ({room.RoomNo})", 520);
        var facility = dialog.AddPicker("施設", App.Care.GetFacilities(), f => f.FacilityId,
                                        room.FacilityId == 0 ? null : room.FacilityId, allowEmpty: false);
        var no = dialog.AddText("居室番号", room.RoomNo, 10, required: true);
        var type = dialog.AddCombo("居室種別", Ui.Choices(Codes.CareRoomTypes, null), room.RoomType);
        var floor = dialog.AddNumber("階", room.FloorNo, 0, 20);
        var area = dialog.AddNumber("面積 (m2)", room.Area, 2);
        dialog.AddHeading("月額費用");
        var rent = dialog.AddNumber("家賃 (非課税)", room.Rent);
        var commonFee = dialog.AddNumber("管理費 (課税10%)", room.CommonFee);
        var meal = dialog.AddNumber("食費 (軽減税率8%)", room.MealFee);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.RoomStatuses, null), room.Status);

        dialog.Validate(() => facility.SelectedItem is CareFacility ? null : "施設を選んでください。");

        if (!dialog.Ask(this)) return;

        room.FacilityId = EditDialog.IdOf<CareFacility>(facility, f => f.FacilityId) ?? 0;
        room.RoomNo = no.Text.Trim();
        room.RoomType = EditDialog.CodeOf(type);
        room.FloorNo = (int)floor.Value;
        room.Area = area.Value;
        room.Rent = rent.Value;
        room.CommonFee = commonFee.Value;
        room.MealFee = meal.Value;
        room.Status = EditDialog.CodeOf(status);

        Run(() =>
        {
            var id = App.Care.SaveRoom(room);
            App.Audit.Log(room.CareRoomId == 0 ? "CREATE" : "UPDATE", FeatureCode, "CARE_ROOM", id, room.RoomNo);
        }, "居室を保存しました。");
    }

    private void EditFacility(CareFacility f)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog("施設の登録", 560);
        var code = dialog.AddText("施設コード", f.FacilityCode, 12, required: true);
        var name = dialog.AddText("施設名", f.FacilityName, 100, required: true);
        var type = dialog.AddCombo("施設種別", Ui.Choices(Codes.FacilityTypes, null), f.FacilityType);
        var address = dialog.AddText("所在地", f.Address);
        var tel = dialog.AddText("電話番号", f.Tel, 20);
        var open = dialog.AddDate("開設日", f.OpenDate ?? DateTime.Today, allowEmpty: true);
        var capacity = dialog.AddNumber("定員", f.Capacity, 0, 500);
        var staff = dialog.AddNumber("職員数", f.StaffCount, 0, 500);
        var license = dialog.AddText("指定介護事業所番号", f.LicenseNo, 30);
        var manager = dialog.AddPicker("施設長", App.Master.GetUsers(true), u => u.UserId, f.ManagerUserId ?? App.UserId);

        if (!dialog.Ask(this)) return;

        f.FacilityCode = code.Text.Trim();
        f.FacilityName = name.Text.Trim();
        f.FacilityType = EditDialog.CodeOf(type);
        f.Address = EditDialog.TextOf(address);
        f.Tel = EditDialog.TextOf(tel);
        f.OpenDate = EditDialog.DateOf(open);
        f.Capacity = (int)capacity.Value;
        f.StaffCount = (int)staff.Value;
        f.LicenseNo = EditDialog.TextOf(license);
        f.ManagerUserId = EditDialog.IdOf<User>(manager, u => u.UserId);

        Run(() =>
        {
            var id = App.Care.SaveFacility(f);
            App.Audit.Log("CREATE", FeatureCode, "FACILITY", id, f.FacilityName);
        }, "施設を登録しました。居室は「居室の新規」から追加してください。");
    }

    private void ShowOccupancy()
    {
        var rows = App.Care.GetFacilities();
        var text = string.Join("\n", rows.Select(f =>
            $"{f.FacilityName}\n  {f.FacilityTypeName} / 定員 {f.Capacity} 名\n" +
            $"  入居 {f.OccupiedCount} / {f.RoomCount} 室 (入居率 {f.OccupancyRate:0.0}%)\n" +
            $"  職員 {f.StaffCount} 名 (入居者 : 職員 = {f.StaffRatio:0.00} : 1)"));
        Ui.Info(this, $"施設別の入居状況\n\n{text}\n\n" +
                      "※ 介護付有料老人ホームの人員配置基準は、要介護者 3 名に対し常勤換算 1 名以上です。\n" +
                      "　 上の比率は在籍人数での目安であり、常勤換算ではありません。");
    }
}

/// <summary>入居者。要介護度と自己負担割合を管理する。</summary>
public sealed class ResidentForm : ListFormBase
{
    private readonly ComboBox _status;
    private readonly ComboBox _level;
    private readonly TextBox _keyword;

    public ResidentForm() : base("RESIDENT", "入居者")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.ResidentStatuses));
        _level = AddFilterCombo("要介護度", Ui.Choices(Codes.CareLevels), 120);
        _keyword = AddFilterText("氏名");

        AddColumn("利用者番号", nameof(Resident.ResidentNo), 110);
        AddColumn("氏名", nameof(Resident.ResidentName), 140);
        AddColumn("フリガナ", nameof(Resident.ResidentKana), 130);
        AddColumn("性別", nameof(Resident.GenderName), 60);
        AddColumn("年齢", nameof(Resident.Age), 55, alignRight: true);
        AddColumn("要介護度", nameof(Resident.CareLevelName), 90);
        AddColumn("自己負担", nameof(Resident.CopayRateDisplay), 80);
        AddColumn("施設", nameof(Resident.FacilityName), 260);
        AddColumn("居室", nameof(Resident.RoomNo), 70);
        AddColumn("身元引受人", nameof(Resident.FamilyName), 140);
        AddColumn("続柄", nameof(Resident.FamilyRelation), 70);
        AddColumn("連絡先", nameof(Resident.FamilyTel), 130);
        AddColumn("請求先", nameof(Resident.PartnerName), 150);
        AddColumn("状態", nameof(Resident.StatusName), 80);
    }

    protected override void LoadData() =>
        Bind(App.Care.GetResidents(Value(_status), Value(_level), Value(_keyword)));

    protected override void OnNew() =>
        Edit(new Resident { CareLevel = "SELF", CopayRate = 0.10m, Status = "ACTIVE" });

    protected override void OnEditSelected()
    {
        var resident = RequireSelection<Resident>();
        if (resident is not null) Edit(resident);
    }

    private void Edit(Resident r)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(r.ResidentId == 0 ? "入居者の登録" : $"入居者の編集 ({r.ResidentNo})", 560);
        var name = dialog.AddText("氏名", r.ResidentName, 60, required: true);
        var kana = dialog.AddText("フリガナ", r.ResidentKana, 60);
        var gender = dialog.AddCombo("性別", new List<Ui.Choice>
        {
            new("", "(未設定)"), new("M", "男性"), new("F", "女性"),
        }, r.Gender);
        var birth = dialog.AddDate("生年月日", r.BirthDate ?? new DateTime(1945, 1, 1), allowEmpty: true);
        dialog.AddHeading("介護保険");
        var level = dialog.AddCombo("要介護度", Ui.Choices(Codes.CareLevels, null), r.CareLevel);
        var insurance = dialog.AddText("被保険者番号", r.InsuranceNo, 20);
        var copay = dialog.AddCombo("自己負担割合", new List<Ui.Choice>
        {
            new("0.10", "1割"), new("0.20", "2割"), new("0.30", "3割"),
        }, r.CopayRate.ToString("0.00"));
        dialog.AddHeading("身元引受人・請求先");
        var family = dialog.AddText("身元引受人", r.FamilyName, 60);
        var relation = dialog.AddText("続柄", r.FamilyRelation, 20);
        var familyTel = dialog.AddText("連絡先", r.FamilyTel, 20);
        var partner = dialog.AddPicker("請求先 (取引先)", App.Master.GetPartners("CUSTOMER"), p => p.PartnerId, r.PartnerId);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.ResidentStatuses, null), r.Status);
        var remarks = dialog.AddMemo("備考", r.Remarks, 60);

        if (!dialog.Ask(this)) return;

        r.ResidentName = name.Text.Trim();
        r.ResidentKana = EditDialog.TextOf(kana);
        r.Gender = string.IsNullOrEmpty(EditDialog.CodeOf(gender)) ? null : EditDialog.CodeOf(gender);
        r.BirthDate = EditDialog.DateOf(birth);
        r.CareLevel = EditDialog.CodeOf(level);
        r.InsuranceNo = EditDialog.TextOf(insurance);
        r.CopayRate = decimal.Parse(EditDialog.CodeOf(copay));
        r.FamilyName = EditDialog.TextOf(family);
        r.FamilyRelation = EditDialog.TextOf(relation);
        r.FamilyTel = EditDialog.TextOf(familyTel);
        r.PartnerId = EditDialog.IdOf<Partner>(partner, p => p.PartnerId);
        r.Status = EditDialog.CodeOf(status);
        r.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Care.SaveResident(r);
            App.Audit.Log(r.ResidentId == 0 ? "CREATE" : "UPDATE", FeatureCode, "RESIDENT", id, r.ResidentName);
        }, "入居者を保存しました。");
    }
}

/// <summary>入居契約。</summary>
public sealed class CareContractForm : ListFormBase
{
    private readonly ComboBox _facility;
    private readonly ComboBox _status;

    public CareContractForm() : base("CARE_CONTRACT", "入居契約")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("承認申請", (_, _) => Submit(), requireEdit: true);
        AddButton("退居", (_, _) => MoveOut(), requireEdit: true);
        AddStandardButtons();

        var facilities = new List<Ui.Choice> { new("", "(すべて)") };
        facilities.AddRange(App.Care.GetFacilities().Select(f => new Ui.Choice(f.FacilityId.ToString(), f.FacilityName)));
        _facility = AddFilterCombo("施設", facilities, 280);
        _status = AddFilterCombo("状態", Ui.Choices(Codes.LeaseStatuses));

        AddColumn("契約番号", nameof(CareContract.ContractNo), 120);
        AddColumn("施設", nameof(CareContract.FacilityName), 280);
        AddColumn("居室", nameof(CareContract.RoomNo), 70);
        AddColumn("入居者", nameof(CareContract.ResidentName), 140);
        AddColumn("要介護度", nameof(CareContract.CareLevelName), 90);
        AddColumn("請求先", nameof(CareContract.BillingPartnerName), 150);
        AddDateColumn("契約日", nameof(CareContract.ContractDate));
        AddDateColumn("入居日", nameof(CareContract.MoveInDate));
        AddDateColumn("退居日", nameof(CareContract.MoveOutDate));
        AddMoneyColumn("入居一時金", nameof(CareContract.EntranceFee), 120);
        AddMoneyColumn("家賃", nameof(CareContract.Rent));
        AddMoneyColumn("管理費", nameof(CareContract.CommonFee), 100);
        AddMoneyColumn("食費", nameof(CareContract.MealFee), 100);
        AddMoneyColumn("月額基本", nameof(CareContract.MonthlyBase));
        AddColumn("状態", nameof(CareContract.StatusName), 90);
    }

    protected override void LoadData()
    {
        int? facilityId = int.TryParse(Value(_facility), out var id) ? id : null;
        var rows = App.Care.GetContracts(Value(_status), facilityId);
        Bind(rows, $"月額基本合計 {rows.Where(r => r.Status == "ACTIVE").Sum(r => r.MonthlyBase):N0} 円");
    }

    protected override void AfterBind() =>
        HighlightRows<CareContract>(c => c.Status == "ACTIVE" && c.BillingPartnerId is null);

    protected override void OnNew() => Edit(new CareContract
    {
        ContractDate = DateTime.Today,
        MoveInDate = DateTime.Today,
        Status = "DRAFT",
        StaffUserId = App.UserId,
    });

    protected override void OnEditSelected()
    {
        var contract = RequireSelection<CareContract>();
        if (contract is not null) Edit(contract);
    }

    private void Edit(CareContract c)
    {
        if (!RequireEdit()) return;

        var rooms = App.Care.GetRooms().Where(r => r.Status != "OCCUPIED" || r.CareRoomId == c.CareRoomId).ToList();

        var dialog = new EditDialog(c.CareContractId == 0 ? "入居契約の登録" : $"入居契約の編集 ({c.ContractNo})", 580);
        var resident = dialog.AddPicker("入居者", App.Care.GetResidents("ACTIVE"), r => r.ResidentId,
                                        c.ResidentId == 0 ? null : c.ResidentId, allowEmpty: false);
        var room = dialog.AddPicker("居室", rooms, r => r.CareRoomId,
                                    c.CareRoomId == 0 ? null : c.CareRoomId, allowEmpty: false);
        var contractDate = dialog.AddDate("契約日", c.ContractDate);
        var moveIn = dialog.AddDate("入居日", c.MoveInDate);
        dialog.AddHeading("費用");
        var entrance = dialog.AddNumber("入居一時金", c.EntranceFee);
        var rent = dialog.AddNumber("家賃 (月額)", c.Rent);
        var commonFee = dialog.AddNumber("管理費 (月額)", c.CommonFee);
        var meal = dialog.AddNumber("食費 (月額)", c.MealFee);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.LeaseStatuses, null), c.Status);
        var staff = dialog.AddPicker("担当", App.Master.GetUsers(true), u => u.UserId, c.StaffUserId);
        var remarks = dialog.AddMemo("備考", c.Remarks, 60);

        dialog.Validate(() => resident.SelectedItem is Resident ? null : "入居者を選んでください。");
        dialog.Validate(() => room.SelectedItem is CareRoom ? null : "居室を選んでください。");

        // 居室を選んだら費用の初期値を入れる
        room.SelectedIndexChanged += (_, _) =>
        {
            if (room.SelectedItem is not CareRoom selected || c.CareContractId != 0) return;
            rent.Value = selected.Rent;
            commonFee.Value = selected.CommonFee;
            meal.Value = selected.MealFee;
        };

        if (!dialog.Ask(this)) return;

        c.ResidentId = EditDialog.IdOf<Resident>(resident, r => r.ResidentId) ?? 0;
        c.CareRoomId = EditDialog.IdOf<CareRoom>(room, r => r.CareRoomId) ?? 0;
        c.ContractDate = contractDate.Value.Date;
        c.MoveInDate = moveIn.Value.Date;
        c.EntranceFee = entrance.Value;
        c.Rent = rent.Value;
        c.CommonFee = commonFee.Value;
        c.MealFee = meal.Value;
        c.Status = EditDialog.CodeOf(status);
        c.StaffUserId = EditDialog.IdOf<User>(staff, u => u.UserId);
        c.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Care.SaveContract(c, App.UserId);
            App.Audit.Log(c.CareContractId == 0 ? "CREATE" : "UPDATE", FeatureCode, "CARE", id, c.ContractNo);
        }, "入居契約を保存しました。");
    }

    private void Submit()
    {
        var c = RequireSelection<CareContract>();
        if (c is null || !RequireEdit()) return;

        if (c.Status is not ("DRAFT" or "PENDING"))
        {
            Ui.Warn(this, "作成中の契約だけが申請できます。");
            return;
        }

        if (!Ui.Confirm(this, $"{c.ResidentName} 様 ({c.FacilityName} {c.RoomNo}) の入居契約を申請します。")) return;

        Run(() =>
        {
            App.Care.SubmitContract(c.CareContractId, App.UserId);
            App.Audit.Log("SUBMIT", FeatureCode, "CARE", c.CareContractId, c.ContractNo);
        }, $"{c.ContractNo} を申請しました。");
    }

    private void MoveOut()
    {
        var c = RequireSelection<CareContract>();
        if (c is null || !RequireEdit()) return;

        var dialog = new EditDialog($"退居 ({c.ResidentName})", 480);
        dialog.AddReadOnly("居室", $"{c.FacilityName} {c.RoomNo}");
        var date = dialog.AddDate("退居日", DateTime.Today);
        var status = dialog.AddCombo("入居者の状態", new List<Ui.Choice>
        {
            new("LEFT", "退去"), new("DECEASED", "逝去"),
        }, "LEFT");

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            App.Care.MoveOut(c.CareContractId, date.Value.Date, EditDialog.CodeOf(status));
            App.Audit.Log("MOVEOUT", FeatureCode, "CARE", c.CareContractId, c.ContractNo);
        }, "退居を登録しました。居室は空きに戻しました。");
    }
}

/// <summary>介護サービスの利用実績。自己負担額は負担割合から自動計算する。</summary>
public sealed class CareUsageForm : ListFormBase
{
    private readonly ComboBox _month;

    public CareUsageForm() : base("CARE_USAGE", "介護サービス利用")
    {
        AddButton("利用を記録", (_, _) => RegisterUsage(), requireEdit: true);
        AddButton("削除", (_, _) => DeleteUsage(), requireEdit: true);
        AddStandardButtons();

        var months = new List<Ui.Choice>();
        for (var i = 0; i < 13; i++)
        {
            var month = DateTime.Today.AddMonths(-i);
            months.Add(new Ui.Choice(month.ToString("yyyyMM"), month.ToString("yyyy年M月")));
        }
        _month = AddFilterCombo("対象年月", months, 140);

        AddDateColumn("利用日", nameof(CareUsage.UsageDate));
        AddColumn("入居者", nameof(CareUsage.ResidentName), 150);
        AddColumn("サービス", nameof(CareUsage.ServiceName), 220);
        AddColumn("区分", nameof(CareUsage.ServiceTypeName), 90);
        AddColumn("数量", nameof(CareUsage.Quantity), 70, "#,##0.##", alignRight: true);
        AddColumn("単位数", nameof(CareUsage.Points), 80, alignRight: true);
        AddMoneyColumn("自己負担額", nameof(CareUsage.Amount), 110);
        AddColumn("請求", nameof(CareUsage.InvoiceId), 70);
    }

    protected override void LoadData()
    {
        var rows = App.Care.GetUsages(Value(_month));
        Bind(rows, $"自己負担額合計 {rows.Sum(r => r.Amount):N0} 円 ({rows.Count} 件)");
    }

    private void RegisterUsage()
    {
        if (!RequireEdit()) return;

        var contracts = App.Care.GetContracts(status: "ACTIVE");
        if (contracts.Count == 0)
        {
            Ui.Warn(this, "入居中の契約がありません。");
            return;
        }

        var dialog = new EditDialog("介護サービス利用の記録", 560);
        var contract = dialog.AddPicker("入居者", contracts, c => c.CareContractId, null, allowEmpty: false);
        var service = dialog.AddPicker("サービス", App.Master.GetCareServices(), s => s.CareServiceId, null, allowEmpty: false);
        var date = dialog.AddDate("利用日", DateTime.Today);
        var quantity = dialog.AddNumber("数量", 1, 2, 100, 0.5m);
        var note = dialog.AddText("メモ", "");
        dialog.AddReadOnly("", "自己負担額 = 単位数 × 10 円 × 自己負担割合 (自費サービスは単価)");

        dialog.Validate(() => contract.SelectedItem is CareContract ? null : "入居者を選んでください。");
        dialog.Validate(() => service.SelectedItem is CareService ? null : "サービスを選んでください。");

        if (!dialog.Ask(this)) return;

        var target = EditDialog.ItemOf<CareContract>(contract)!;
        var item = EditDialog.ItemOf<CareService>(service)!;

        Run(() =>
        {
            App.Care.RegisterUsage(target.CareContractId, item.CareServiceId, date.Value.Date,
                                   quantity.Value, App.UserId, EditDialog.TextOf(note));
            App.Audit.Log("CREATE", FeatureCode, "CARE_USAGE", target.CareContractId, item.ServiceName);
            SetStatus($"{target.ResidentName} / {item.ServiceName} " +
                      $"自己負担 {item.CalcCopay(target.CopayRate) * quantity.Value:N0} 円を記録しました。");
        });
    }

    private void DeleteUsage()
    {
        var usage = RequireSelection<CareUsage>();
        if (usage is null || !RequireEdit()) return;

        if (usage.InvoiceId.HasValue)
        {
            Ui.Warn(this, "請求済みの利用実績は削除できません。");
            return;
        }

        if (!Ui.Confirm(this, $"{usage.ResidentName} / {usage.ServiceName} ({usage.UsageDate:yyyy/MM/dd}) を削除します。")) return;

        Run(() =>
        {
            App.Care.DeleteUsage(usage.UsageId);
            App.Audit.Log("DELETE", FeatureCode, "CARE_USAGE", usage.UsageId, usage.ServiceName);
        }, "削除しました。");
    }
}

/// <summary>施設の月次請求。家賃・管理費・食費・介護サービス自己負担をまとめて請求する。</summary>
public sealed class CareBillingForm : ListFormBase
{
    private readonly ComboBox _month;

    public CareBillingForm() : base("CARE_BILLING", "施設月次請求")
    {
        AddButton("この月の請求をまとめて作成", (_, _) => CreateInvoices(), requireEdit: true);
        AddButton("明細を見る", (_, _) => ShowDetail());
        AddStandardButtons();

        var months = new List<Ui.Choice>();
        for (var i = -1; i < 12; i++)
        {
            var month = DateTime.Today.AddMonths(-i);
            months.Add(new Ui.Choice(month.ToString("yyyyMM"), month.ToString("yyyy年M月")));
        }
        _month = AddFilterCombo("対象年月", months, 140);

        AddColumn("請求番号", nameof(Invoice.InvoiceNo), 130);
        AddDateColumn("請求日", nameof(Invoice.InvoiceDate));
        AddColumn("請求先", nameof(Invoice.PartnerName), 170);
        AddColumn("件名", nameof(Invoice.Subject), 360);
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
        var rows = App.Invoices.Search(segmentCode: "04", billingYm: Value(_month));
        Bind(rows, $"請求額合計 {rows.Sum(r => r.TotalAmount):N0} 円 / 未入金 {rows.Sum(r => r.UnpaidAmount):N0} 円");
    }

    protected override void AfterBind() => HighlightRows<Invoice>(i => i.IsOverdue);

    protected override void OnEditSelected() => ShowDetail();

    private void CreateInvoices()
    {
        if (!RequireEdit()) return;

        var ym = Value(_month);
        if (ym is null) return;

        if (!Ui.Confirm(this,
            $"{ym[..4]}年{ym[4..]}月分の施設利用料を請求します。\n\n" +
            "家賃 (非課税) + 管理費 (課税10%) + 食費 (軽減税率8%) + 介護サービス自己負担 (不課税)\n" +
            "の構成で、入居中の契約ぶんをまとめて作成します。"))
            return;

        Run(() =>
        {
            var count = App.Care.CreateMonthlyInvoices(ym, DateTime.Today, App.UserId);
            App.Audit.Log("BILLING", FeatureCode, detail: $"{ym} 施設請求 {count} 件");
            SetStatus(count == 0 ? "作成対象がありません (既に請求済みです)。" : $"{count} 件の請求を作成しました。");
        });
    }

    private void ShowDetail()
    {
        var invoice = RequireSelection<Invoice>();
        if (invoice is null) return;

        var full = App.Invoices.Get(invoice.InvoiceId);
        if (full is null) return;

        var taxes = App.Master.GetTaxClasses().ToDictionary(t => t.TaxClassId, t => t.TaxClassName);
        var lines = string.Join("\n", full.Lines.Select(l =>
            $"  {l.ItemName,-32} {l.Amount,12:N0} 円  ({(l.TaxClassId.HasValue ? taxes[l.TaxClassId.Value] : "")} 税額 {l.TaxAmount:N0} 円)"));

        Ui.Info(this,
            $"{full.InvoiceNo}  {full.Subject}\n請求先 : {full.PartnerName}\n\n{lines}\n\n" +
            $"  税抜合計 {full.SubTotal:N0} 円 / 消費税 {full.TaxAmount:N0} 円 / 請求額 {full.TotalAmount:N0} 円");
    }
}

/// <summary>職員シフト。日付 × 職員の一覧で確認する。</summary>
public sealed class ShiftForm : ListFormBase
{
    private readonly ComboBox _facility;
    private readonly DateTimePicker _from;
    private readonly DateTimePicker _to;

    public ShiftForm() : base("SHIFT", "職員シフト")
    {
        AddButton("シフトを登録", (_, _) => EditShift(), requireEdit: true);
        AddButton("削除", (_, _) => DeleteShift(), requireEdit: true);
        AddStandardButtons();

        var facilities = App.Care.GetFacilities()
            .Select(f => new Ui.Choice(f.FacilityId.ToString(), f.FacilityName)).ToList();
        _facility = AddFilterCombo("施設", facilities, 280);
        _from = AddFilterDate("期間", DateTime.Today.AddDays(-7));
        _to = AddFilterDate("〜", DateTime.Today.AddDays(14));

        AddDateColumn("日付", nameof(StaffShift.ShiftDate));
        AddColumn("職員", nameof(StaffShift.UserName), 140);
        AddColumn("勤務区分", nameof(StaffShift.ShiftTypeName), 90);
        AddColumn("時間帯", nameof(StaffShift.TimeRange), 120);
        AddColumn("職種", nameof(StaffShift.JobType), 140);
        AddColumn("メモ", nameof(StaffShift.Note), 260);
    }

    protected override void LoadData()
    {
        if (!int.TryParse(Value(_facility), out var facilityId))
        {
            Bind(new List<StaffShift>(), "施設を選んでください。");
            return;
        }

        var rows = App.Care.GetShifts(facilityId,
            Value(_from) ?? DateTime.Today.AddDays(-7), Value(_to) ?? DateTime.Today.AddDays(14));
        var night = rows.Count(r => r.ShiftType == "NIGHT");
        Bind(rows, $"夜勤 {night} 件");
    }

    private void EditShift()
    {
        if (!RequireEdit()) return;
        if (!int.TryParse(Value(_facility), out var facilityId))
        {
            Ui.Warn(this, "施設を選んでください。");
            return;
        }

        var current = Selected<StaffShift>();

        var dialog = new EditDialog("シフトの登録", 520);
        var user = dialog.AddPicker("職員", App.Master.GetUsers(true), u => u.UserId, current?.UserId, allowEmpty: false);
        var date = dialog.AddDate("日付", current?.ShiftDate ?? DateTime.Today);
        var type = dialog.AddCombo("勤務区分", Ui.Choices(Codes.ShiftTypes, null), current?.ShiftType ?? "DAY");
        var start = dialog.AddText("開始時刻 (HH:mm)", current?.StartTime?.ToString(@"hh\:mm") ?? "08:30", 5);
        var end = dialog.AddText("終了時刻 (HH:mm)", current?.EndTime?.ToString(@"hh\:mm") ?? "17:30", 5);
        var job = dialog.AddCombo("職種", new List<Ui.Choice>
        {
            new("介護職員", "介護職員"), new("看護職員", "看護職員"),
            new("生活相談員", "生活相談員"), new("機能訓練指導員", "機能訓練指導員"),
        }, current?.JobType ?? "介護職員");
        var note = dialog.AddText("メモ", current?.Note);

        dialog.Validate(() => user.SelectedItem is User ? null : "職員を選んでください。");

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            App.Care.SaveShift(new StaffShift
            {
                FacilityId = facilityId,
                ShiftDate = date.Value.Date,
                UserId = EditDialog.IdOf<User>(user, u => u.UserId) ?? 0,
                ShiftType = EditDialog.CodeOf(type),
                StartTime = TimeSpan.TryParse(start.Text, out var s) ? s : null,
                EndTime = TimeSpan.TryParse(end.Text, out var e) ? e : null,
                JobType = EditDialog.CodeOf(job),
                Note = EditDialog.TextOf(note),
            });
            App.Audit.Log("SHIFT", FeatureCode, "FACILITY", facilityId, date.Value.ToString("yyyy/MM/dd"));
        }, "シフトを登録しました。");
    }

    private void DeleteShift()
    {
        var shift = RequireSelection<StaffShift>();
        if (shift is null || !RequireEdit()) return;

        if (!Ui.Confirm(this, $"{shift.ShiftDate:yyyy/MM/dd} {shift.UserName} のシフトを削除します。")) return;

        Run(() => App.Care.DeleteShift(shift.ShiftId), "削除しました。");
    }
}
