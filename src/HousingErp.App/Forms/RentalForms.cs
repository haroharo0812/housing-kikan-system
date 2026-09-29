namespace HousingErp.App.Forms;

/*====================================================================
 * ③ 賃貸事業の画面
 *==================================================================*/

/// <summary>賃貸物件と部屋。空室の把握が主目的。</summary>
public sealed class RentalRoomForm : ListFormBase
{
    private readonly ComboBox _building;
    private readonly ComboBox _status;

    public RentalRoomForm() : base("BUILDING", "賃貸物件・部屋")
    {
        AddButton("物件の登録", (_, _) => EditBuilding(new RentalBuilding { ManageType = "OWNED", BuildingType = "APARTMENT" }), requireEdit: true);
        AddButton("部屋の新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("部屋の編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("物件別の稼働", (_, _) => ShowOccupancy());
        AddStandardButtons();

        var buildings = new List<Ui.Choice> { new("", "(すべて)") };
        buildings.AddRange(App.Rental.GetBuildings().Select(b => new Ui.Choice(b.BuildingId.ToString(), b.BuildingName)));
        _building = AddFilterCombo("建物", buildings, 220);
        _status = AddFilterCombo("状態", Ui.Choices(Codes.RoomStatuses));

        AddColumn("建物", nameof(RentalRoom.BuildingName), 200);
        AddColumn("部屋番号", nameof(RentalRoom.RoomNo), 90);
        AddColumn("間取り", nameof(RentalRoom.FloorPlan), 80);
        AddColumn("面積(m2)", nameof(RentalRoom.Area), 90, "#,##0.00", alignRight: true);
        AddColumn("階", nameof(RentalRoom.FloorNo), 50, alignRight: true);
        AddMoneyColumn("賃料", nameof(RentalRoom.Rent));
        AddMoneyColumn("共益費", nameof(RentalRoom.CommonFee), 90);
        AddMoneyColumn("駐車場", nameof(RentalRoom.ParkingFee), 90);
        AddMoneyColumn("月額合計", nameof(RentalRoom.MonthlyTotal));
        AddColumn("状態", nameof(RentalRoom.StatusName), 100);
        AddColumn("入居者", nameof(RentalRoom.TenantName), 160);
    }

    protected override void LoadData()
    {
        int? buildingId = int.TryParse(Value(_building), out var id) ? id : null;
        var rows = App.Rental.GetRooms(buildingId, Value(_status));
        var occupied = rows.Count(r => r.Status == "OCCUPIED");
        var rate = rows.Count == 0 ? 0 : 100m * occupied / rows.Count;
        Bind(rows, $"入居 {occupied} / {rows.Count} 室 (入居率 {rate:0.0}%) / 月額賃料 " +
                   $"{rows.Where(r => r.Status == "OCCUPIED").Sum(r => r.MonthlyTotal):N0} 円");
    }

    protected override void AfterBind() => HighlightRows<RentalRoom>(r => r.Status == "VACANT");

    protected override void OnNew() => Edit(new RentalRoom { Status = "VACANT", DepositMonths = 1, KeyMoneyMonths = 1 });

    protected override void OnEditSelected()
    {
        var room = RequireSelection<RentalRoom>();
        if (room is not null) Edit(room);
    }

    private void Edit(RentalRoom room)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(room.RoomId == 0 ? "部屋の登録" : $"部屋の編集 ({room.BuildingName} {room.RoomNo})", 520);
        var building = dialog.AddPicker("建物", App.Rental.GetBuildings(), b => b.BuildingId,
                                        room.BuildingId == 0 ? null : room.BuildingId, allowEmpty: false);
        var no = dialog.AddText("部屋番号", room.RoomNo, 10, required: true);
        var plan = dialog.AddText("間取り", room.FloorPlan, 20);
        var area = dialog.AddNumber("面積 (m2)", room.Area, 2);
        var floor = dialog.AddNumber("階", room.FloorNo, 0, 50);
        dialog.AddHeading("賃料条件");
        var rent = dialog.AddNumber("賃料 (月額)", room.Rent);
        var commonFee = dialog.AddNumber("共益費", room.CommonFee);
        var parking = dialog.AddNumber("駐車場使用料", room.ParkingFee);
        var deposit = dialog.AddNumber("敷金 (か月)", room.DepositMonths, 1, 12);
        var keyMoney = dialog.AddNumber("礼金 (か月)", room.KeyMoneyMonths, 1, 12);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.RoomStatuses, null), room.Status);
        var remarks = dialog.AddMemo("備考", room.Remarks, 60);

        dialog.Validate(() => building.SelectedItem is RentalBuilding ? null : "建物を選んでください。");

        if (!dialog.Ask(this)) return;

        room.BuildingId = EditDialog.IdOf<RentalBuilding>(building, b => b.BuildingId) ?? 0;
        room.RoomNo = no.Text.Trim();
        room.FloorPlan = EditDialog.TextOf(plan);
        room.Area = area.Value;
        room.FloorNo = (int)floor.Value;
        room.Rent = rent.Value;
        room.CommonFee = commonFee.Value;
        room.ParkingFee = parking.Value;
        room.DepositMonths = deposit.Value;
        room.KeyMoneyMonths = keyMoney.Value;
        room.Status = EditDialog.CodeOf(status);
        room.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Rental.SaveRoom(room);
            App.Audit.Log(room.RoomId == 0 ? "CREATE" : "UPDATE", FeatureCode, "ROOM", id, room.RoomNo);
        }, "部屋を保存しました。");
    }

    private void EditBuilding(RentalBuilding b)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog("賃貸物件の登録", 560);
        var code = dialog.AddText("建物コード", b.BuildingCode, 12, required: true);
        var name = dialog.AddText("建物名", b.BuildingName, 100, required: true);
        var address = dialog.AddText("所在地", b.Address);
        var type = dialog.AddCombo("種別", Ui.Choices(Codes.BuildingTypes, null), b.BuildingType);
        var structure = dialog.AddText("構造", b.StructureName, 20);
        var year = dialog.AddNumber("築年", b.BuiltYear == 0 ? DateTime.Today.Year : b.BuiltYear, 0, 2100, 1900);
        var rooms = dialog.AddNumber("総戸数", b.RoomCount, 0, 999);
        var manage = dialog.AddCombo("管理形態", Ui.Choices(Codes.ManageTypes, null), b.ManageType);
        var owner = dialog.AddPicker("オーナー", App.Master.GetPartners("OWNER"), p => p.PartnerId, b.OwnerPartnerId);
        var manager = dialog.AddPicker("管理担当", App.Master.GetUsers(true), u => u.UserId, b.ManagerUserId ?? App.UserId);

        if (!dialog.Ask(this)) return;

        b.BuildingCode = code.Text.Trim();
        b.BuildingName = name.Text.Trim();
        b.Address = EditDialog.TextOf(address);
        b.BuildingType = EditDialog.CodeOf(type);
        b.StructureName = EditDialog.TextOf(structure);
        b.BuiltYear = (int)year.Value;
        b.RoomCount = (int)rooms.Value;
        b.ManageType = EditDialog.CodeOf(manage);
        b.OwnerPartnerId = EditDialog.IdOf<Partner>(owner, p => p.PartnerId);
        b.ManagerUserId = EditDialog.IdOf<User>(manager, u => u.UserId);

        Run(() =>
        {
            var id = App.Rental.SaveBuilding(b);
            App.Audit.Log("CREATE", FeatureCode, "BUILDING", id, b.BuildingName);
        }, "賃貸物件を登録しました。部屋は「部屋の新規」から追加してください。");
    }

    private void ShowOccupancy()
    {
        var rows = App.Rental.GetOccupancy();
        var text = string.Join("\n", rows.Select(r =>
            $"{r.BuildingName}\n  入居 {r.OccupiedCount} / {r.RoomCount} 室 (入居率 {r.OccupancyRate:0.0}%)\n" +
            $"  賃料収入 {r.MonthlyRentTotal:N0} 円 / 満室想定 {r.PotentialRentTotal:N0} 円 (空室損 {r.VacancyLoss:N0} 円)"));
        Ui.Info(this, $"物件別の稼働状況\n\n{text}");
    }
}

/// <summary>入居申込と審査。</summary>
public sealed class RentalApplicationForm : ListFormBase
{
    private readonly ComboBox _result;

    public RentalApplicationForm() : base("RENTAL_APP", "入居申込・審査")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("審査結果を登録", (_, _) => Screen(), requireEdit: true);
        AddButton("契約を作成", (_, _) => CreateLease(), requireEdit: true);
        AddStandardButtons();

        _result = AddFilterCombo("審査", Ui.Choices(Codes.ScreeningResults));

        AddColumn("申込番号", nameof(RentalApplication.ApplicationNo), 120);
        AddDateColumn("申込日", nameof(RentalApplication.ApplicationDate));
        AddColumn("建物", nameof(RentalApplication.BuildingName), 180);
        AddColumn("部屋", nameof(RentalApplication.RoomNo), 70);
        AddColumn("申込者", nameof(RentalApplication.ApplicantName), 140);
        AddColumn("電話", nameof(RentalApplication.Tel), 120);
        AddColumn("職業", nameof(RentalApplication.Occupation), 100);
        AddMoneyColumn("年収", nameof(RentalApplication.AnnualIncome), 120);
        AddMoneyColumn("賃料", nameof(RentalApplication.RoomRent), 100);
        AddColumn("家賃負担率(%)", nameof(RentalApplication.RentBurdenRate), 110, "#,##0.0", alignRight: true);
        AddColumn("保証会社", nameof(RentalApplication.GuaranteeCompanyName), 170);
        AddDateColumn("入居希望", nameof(RentalApplication.DesiredMoveIn));
        AddColumn("審査", nameof(RentalApplication.ScreeningResultName), 80);
        AddColumn("審査メモ", nameof(RentalApplication.ScreeningNote), 260);
    }

    protected override void LoadData() => Bind(App.Rental.GetApplications(Value(_result)));

    protected override void AfterBind() => HighlightRows<RentalApplication>(a => a.RentBurdenRate > 30);

    protected override void OnNew() => Edit(new RentalApplication
    {
        ApplicationDate = DateTime.Today,
        DesiredMoveIn = DateTime.Today.AddMonths(1),
        ScreeningResult = "PENDING",
        StaffUserId = App.UserId,
    });

    protected override void OnEditSelected()
    {
        var app = RequireSelection<RentalApplication>();
        if (app is not null) Edit(app);
    }

    private void Edit(RentalApplication a)
    {
        if (!RequireEdit()) return;

        var rooms = App.Rental.GetRooms().Where(r => r.Status is "VACANT" or "RESERVED" || r.RoomId == a.RoomId).ToList();

        var dialog = new EditDialog(a.ApplicationId == 0 ? "入居申込の登録" : $"入居申込の編集 ({a.ApplicationNo})", 580);
        var room = dialog.AddPicker("部屋", rooms, r => r.RoomId, a.RoomId == 0 ? null : a.RoomId, allowEmpty: false);
        var name = dialog.AddText("申込者", a.ApplicantName, 60, required: true);
        var kana = dialog.AddText("フリガナ", a.ApplicantKana, 60);
        var tel = dialog.AddText("電話番号", a.Tel, 20);
        var email = dialog.AddText("メールアドレス", a.Email, 120);
        var job = dialog.AddText("職業・勤務先", a.Occupation, 60);
        var income = dialog.AddNumber("年収", a.AnnualIncome);
        dialog.AddHeading("保証");
        var guarantor = dialog.AddText("連帯保証人", a.GuarantorName, 60);
        var company = dialog.AddPicker("保証会社", App.Master.GetPartners("SUPPLIER"), p => p.PartnerId, a.GuaranteeCompanyId);
        dialog.AddHeading("日程");
        var date = dialog.AddDate("申込日", a.ApplicationDate);
        var moveIn = dialog.AddDate("入居希望日", a.DesiredMoveIn, allowEmpty: true);
        var staff = dialog.AddPicker("受付担当", App.Master.GetUsers(true), u => u.UserId, a.StaffUserId);

        dialog.Validate(() => room.SelectedItem is RentalRoom ? null : "部屋を選んでください。");

        if (!dialog.Ask(this)) return;

        a.RoomId = EditDialog.IdOf<RentalRoom>(room, r => r.RoomId) ?? 0;
        a.ApplicantName = name.Text.Trim();
        a.ApplicantKana = EditDialog.TextOf(kana);
        a.Tel = EditDialog.TextOf(tel);
        a.Email = EditDialog.TextOf(email);
        a.Occupation = EditDialog.TextOf(job);
        a.AnnualIncome = income.Value;
        a.GuarantorName = EditDialog.TextOf(guarantor);
        a.GuaranteeCompanyId = EditDialog.IdOf<Partner>(company, p => p.PartnerId);
        a.ApplicationDate = date.Value.Date;
        a.DesiredMoveIn = EditDialog.DateOf(moveIn);
        a.StaffUserId = EditDialog.IdOf<User>(staff, u => u.UserId);

        Run(() =>
        {
            var id = App.Rental.SaveApplication(a);
            App.Audit.Log(a.ApplicationId == 0 ? "CREATE" : "UPDATE", FeatureCode, "RENTAL_APP", id, a.ApplicantName);
        }, "入居申込を保存しました。");
    }

    private void Screen()
    {
        var a = RequireSelection<RentalApplication>();
        if (a is null || !RequireEdit()) return;

        var dialog = new EditDialog($"入居審査 ({a.ApplicantName})", 540);
        dialog.AddReadOnly("部屋", $"{a.BuildingName} {a.RoomNo}");
        dialog.AddReadOnly("賃料", $"{a.RoomRent:N0} 円 / 年収 {a.AnnualIncome:N0} 円");
        dialog.AddReadOnly("家賃負担率", $"{a.RentBurdenRate:0.0}% (目安は 30% 以内)");
        var passed = dialog.AddCheck("審査結果", a.ScreeningResult != "REJECTED", "承認する (チェックを外すと否決)");
        var note = dialog.AddMemo("審査メモ", a.ScreeningNote, 70);

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            App.Rental.Screen(a.ApplicationId, passed.Checked, EditDialog.TextOf(note), App.UserId);
            App.Audit.Log("SCREEN", FeatureCode, "RENTAL_APP", a.ApplicationId,
                          passed.Checked ? "承認" : "否決");
        }, passed.Checked ? "審査を承認しました。「契約を作成」へ進めます。" : "審査を否決しました。部屋は空室に戻しました。");
    }

    /// <summary>審査を通った申込から、入居者の取引先登録と賃貸借契約をまとめて作る。</summary>
    private void CreateLease()
    {
        var a = RequireSelection<RentalApplication>();
        if (a is null || !RequireEdit()) return;

        if (a.ScreeningResult != "PASSED")
        {
            Ui.Warn(this, "審査を承認した申込だけが契約に進めます。");
            return;
        }

        var room = App.Rental.GetRooms().First(r => r.RoomId == a.RoomId);

        var dialog = new EditDialog($"賃貸借契約の作成 ({a.ApplicantName})", 560);
        dialog.AddReadOnly("部屋", $"{a.BuildingName} {a.RoomNo}");
        var contractDate = dialog.AddDate("契約日", DateTime.Today);
        var start = dialog.AddDate("入居開始日", a.DesiredMoveIn ?? DateTime.Today);
        var months = dialog.AddNumber("契約期間 (月)", 24, 0, 120);
        var rent = dialog.AddNumber("賃料", room.Rent);
        var commonFee = dialog.AddNumber("共益費", room.CommonFee);
        var parking = dialog.AddNumber("駐車場使用料", room.ParkingFee);
        var deposit = dialog.AddNumber("敷金", room.Rent * room.DepositMonths);
        var keyMoney = dialog.AddNumber("礼金", room.Rent * room.KeyMoneyMonths);
        var payDay = dialog.AddNumber("支払日", 27, 0, 31, 1);

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            var partnerId = App.Master.SavePartner(new Partner
            {
                PartnerName = a.ApplicantName,
                PartnerKana = a.ApplicantKana,
                PartnerType = "CUSTOMER",
                IsIndividual = true,
                Tel = a.Tel,
                Email = a.Email,
                ClosingDay = 31,
                PaymentMonths = 0,
                PaymentDay = (byte)payDay.Value,
            });

            var lease = new LeaseContract
            {
                RoomId = a.RoomId,
                ApplicationId = a.ApplicationId,
                PartnerId = partnerId,
                ContractDate = contractDate.Value.Date,
                StartDate = start.Value.Date,
                EndDate = start.Value.Date.AddMonths((int)months.Value),
                ContractMonths = (int)months.Value,
                Rent = rent.Value,
                CommonFee = commonFee.Value,
                ParkingFee = parking.Value,
                DepositAmount = deposit.Value,
                KeyMoney = keyMoney.Value,
                PaymentDay = (byte)payDay.Value,
                Status = "DRAFT",
                StaffUserId = App.UserId,
            };

            var leaseId = App.Rental.SaveLease(lease, App.UserId);
            App.Audit.Log("CREATE", FeatureCode, "LEASE", leaseId, a.ApplicantName);
            SetStatus("賃貸借契約を作成しました。賃貸借契約の画面から承認申請してください。");
        });
    }
}

/// <summary>賃貸借契約。更新案内の対象抽出も行う。</summary>
public sealed class LeaseForm : ListFormBase
{
    private readonly ComboBox _status;
    private readonly TextBox _keyword;
    private readonly CheckBox _renewalOnly;

    public LeaseForm() : base("LEASE", "賃貸借契約")
    {
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("承認申請", (_, _) => Submit(), requireEdit: true);
        AddButton("契約更新", (_, _) => Renew(), requireEdit: true);
        AddButton("解約予告", (_, _) => RegisterTermination(), requireEdit: true);
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.LeaseStatuses));
        _keyword = AddFilterText("入居者・建物");
        _renewalOnly = AddFilterCheck("更新期限が90日以内のみ");

        AddColumn("契約番号", nameof(LeaseContract.ContractNo), 120);
        AddColumn("建物", nameof(LeaseContract.BuildingName), 190);
        AddColumn("部屋", nameof(LeaseContract.RoomNo), 70);
        AddColumn("入居者", nameof(LeaseContract.PartnerName), 150);
        AddDateColumn("契約日", nameof(LeaseContract.ContractDate));
        AddDateColumn("開始日", nameof(LeaseContract.StartDate));
        AddDateColumn("満了日", nameof(LeaseContract.EndDate));
        AddColumn("残日数", nameof(LeaseContract.DaysToExpiry), 70, alignRight: true);
        AddMoneyColumn("賃料", nameof(LeaseContract.Rent));
        AddMoneyColumn("共益費", nameof(LeaseContract.CommonFee), 90);
        AddMoneyColumn("駐車場", nameof(LeaseContract.ParkingFee), 90);
        AddMoneyColumn("月額合計", nameof(LeaseContract.MonthlyTotal));
        AddMoneyColumn("敷金", nameof(LeaseContract.DepositAmount));
        AddColumn("更新回数", nameof(LeaseContract.RenewalCount), 80, alignRight: true);
        AddColumn("状態", nameof(LeaseContract.StatusName), 90);
    }

    protected override void LoadData()
    {
        var rows = _renewalOnly.Checked
            ? App.Rental.GetRenewalDue()
            : App.Rental.GetLeases(Value(_status), null, Value(_keyword));

        Bind(rows, $"月額賃料合計 {rows.Where(r => r.Status == "ACTIVE").Sum(r => r.MonthlyTotal):N0} 円");
    }

    protected override void AfterBind() => HighlightRows<LeaseContract>(l => l.IsRenewalDue);

    protected override void OnEditSelected()
    {
        var lease = RequireSelection<LeaseContract>();
        if (lease is null || !RequireEdit()) return;

        var dialog = new EditDialog($"賃貸借契約の編集 ({lease.ContractNo})", 560);
        dialog.AddReadOnly("部屋", $"{lease.BuildingName} {lease.RoomNo}");
        dialog.AddReadOnly("入居者", lease.PartnerName);
        var contractDate = dialog.AddDate("契約日", lease.ContractDate);
        var start = dialog.AddDate("開始日", lease.StartDate);
        var end = dialog.AddDate("満了日", lease.EndDate);
        var rent = dialog.AddNumber("賃料", lease.Rent);
        var commonFee = dialog.AddNumber("共益費", lease.CommonFee);
        var parking = dialog.AddNumber("駐車場使用料", lease.ParkingFee);
        var deposit = dialog.AddNumber("敷金", lease.DepositAmount);
        var payDay = dialog.AddNumber("支払日", lease.PaymentDay, 0, 31, 1);
        var status = dialog.AddCombo("状態", Ui.Choices(Codes.LeaseStatuses, null), lease.Status);
        var remarks = dialog.AddMemo("備考", lease.Remarks, 60);

        if (!dialog.Ask(this)) return;

        lease.ContractDate = contractDate.Value.Date;
        lease.StartDate = start.Value.Date;
        lease.EndDate = end.Value.Date;
        lease.Rent = rent.Value;
        lease.CommonFee = commonFee.Value;
        lease.ParkingFee = parking.Value;
        lease.DepositAmount = deposit.Value;
        lease.PaymentDay = (byte)payDay.Value;
        lease.Status = EditDialog.CodeOf(status);
        lease.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            App.Rental.SaveLease(lease, App.UserId);
            App.Audit.Log("UPDATE", FeatureCode, "LEASE", lease.LeaseId, lease.ContractNo);
        }, "賃貸借契約を保存しました。");
    }

    private void Submit()
    {
        var lease = RequireSelection<LeaseContract>();
        if (lease is null || !RequireEdit()) return;

        if (lease.Status is not ("DRAFT" or "PENDING"))
        {
            Ui.Warn(this, "作成中の契約だけが申請できます。");
            return;
        }

        if (!Ui.Confirm(this, $"{lease.BuildingName} {lease.RoomNo} {lease.PartnerName} 様 (月額 {lease.MonthlyTotal:N0} 円) を申請します。")) return;

        Run(() =>
        {
            App.Rental.SubmitLease(lease.LeaseId, App.UserId);
            App.Audit.Log("SUBMIT", FeatureCode, "LEASE", lease.LeaseId, lease.ContractNo);
        }, $"{lease.ContractNo} を申請しました。");
    }

    private void Renew()
    {
        var lease = RequireSelection<LeaseContract>();
        if (lease is null || !RequireEdit()) return;

        var dialog = new EditDialog($"契約更新 ({lease.ContractNo})", 480);
        dialog.AddReadOnly("入居者", lease.PartnerName);
        dialog.AddReadOnly("現在の満了日", lease.EndDate.ToString("yyyy/MM/dd"));
        var months = dialog.AddNumber("更新期間 (月)", 24, 0, 120);

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            App.Rental.Renew(lease.LeaseId, (int)months.Value);
            App.Audit.Log("RENEW", FeatureCode, "LEASE", lease.LeaseId, lease.ContractNo);
        }, $"契約を {months.Value} か月更新しました。");
    }

    private void RegisterTermination()
    {
        var lease = RequireSelection<LeaseContract>();
        if (lease is null || !RequireEdit()) return;

        if (lease.Status != "ACTIVE")
        {
            Ui.Warn(this, "入居中の契約だけが解約できます。");
            return;
        }

        var dialog = new EditDialog($"解約予告 ({lease.ContractNo})", 540);
        dialog.AddReadOnly("部屋", $"{lease.BuildingName} {lease.RoomNo}");
        dialog.AddReadOnly("敷金", $"{lease.DepositAmount:N0} 円");
        var notice = dialog.AddDate("予告日", DateTime.Today);
        var moveOut = dialog.AddDate("退去予定日", DateTime.Today.AddMonths(1));
        var reason = dialog.AddText("解約理由", "");
        var restoration = dialog.AddNumber("原状回復費 (見込)", 0);
        var unpaid = dialog.AddNumber("未収賃料", 0);

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            var id = App.Rental.RegisterTermination(new LeaseTermination
            {
                LeaseId = lease.LeaseId,
                NoticeDate = notice.Value.Date,
                MoveOutDate = moveOut.Value.Date,
                Reason = EditDialog.TextOf(reason),
                DepositAmount = lease.DepositAmount,
                RestorationCost = restoration.Value,
                UnpaidAmount = unpaid.Value,
                Status = "NOTICE",
                StaffUserId = App.UserId,
            });
            App.Audit.Log("TERMINATE", FeatureCode, "LEASE", lease.LeaseId, lease.ContractNo);
            SetStatus($"解約予告を登録しました (敷金返還見込 {lease.DepositAmount - restoration.Value - unpaid.Value:N0} 円)。");
        });
    }
}

/// <summary>月次賃料請求。月をまとめて作る。</summary>
public sealed class LeaseBillingForm : ListFormBase
{
    private readonly ComboBox _month;

    public LeaseBillingForm() : base("LEASE_BILLING", "月次賃料請求")
    {
        AddButton("この月の請求をまとめて作成", (_, _) => CreateBillings(), requireEdit: true);
        AddStandardButtons();

        var months = new List<Ui.Choice>();
        for (var i = -1; i < 12; i++)
        {
            var month = DateTime.Today.AddMonths(-i);
            months.Add(new Ui.Choice(month.ToString("yyyyMM"), month.ToString("yyyy年M月")));
        }
        _month = AddFilterCombo("対象年月", months, 140);

        AddColumn("対象年月", nameof(LeaseBilling.BillingYmDisplay), 110);
        AddColumn("建物", nameof(LeaseBilling.BuildingName), 190);
        AddColumn("部屋", nameof(LeaseBilling.RoomNo), 70);
        AddColumn("入居者", nameof(LeaseBilling.PartnerName), 150);
        AddMoneyColumn("賃料", nameof(LeaseBilling.Rent));
        AddMoneyColumn("共益費", nameof(LeaseBilling.CommonFee), 90);
        AddMoneyColumn("駐車場", nameof(LeaseBilling.ParkingFee), 90);
        AddMoneyColumn("請求額 (税込)", nameof(LeaseBilling.TotalAmount), 130);
        AddColumn("請求番号", nameof(LeaseBilling.InvoiceNo), 130);
        AddColumn("入金状況", nameof(LeaseBilling.InvoiceStatusName), 100);
    }

    protected override void LoadData()
    {
        var rows = App.Rental.GetBillings(Value(_month));
        Bind(rows, $"請求額合計 {rows.Sum(r => r.TotalAmount):N0} 円 / 未入金 " +
                   $"{rows.Count(r => r.InvoiceStatus is "OPEN" or "PARTIAL")} 件");
    }

    protected override void AfterBind() =>
        HighlightRows<LeaseBilling>(b => b.InvoiceStatus is "OPEN" or "PARTIAL");

    private void CreateBillings()
    {
        if (!RequireEdit()) return;

        var ym = Value(_month);
        if (ym is null) return;

        if (!Ui.Confirm(this,
            $"{ym[..4]}年{ym[4..]}月分の賃料を、入居中のすべての部屋について請求します。\n" +
            "既に請求済みの契約は飛ばします。\n\n" +
            "家賃・共益費は非課税、駐車場使用料は課税10%として明細を分けます。"))
            return;

        Run(() =>
        {
            var count = App.Rental.CreateMonthlyBillings(ym, DateTime.Today, App.UserId);
            App.Audit.Log("BILLING", FeatureCode, detail: $"{ym} 賃料請求 {count} 件");
            SetStatus(count == 0 ? "作成対象がありません (既に請求済みです)。" : $"{count} 件の請求を作成しました。");
        });
    }
}

/// <summary>解約・敷金精算。</summary>
public sealed class TerminationForm : ListFormBase
{
    private readonly ComboBox _status;

    public TerminationForm() : base("TERMINATION", "解約・敷金精算")
    {
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("退去を確定", (_, _) => CompleteMoveOut(), requireEdit: true);
        AddButton("敷金精算を確定", (_, _) => Settle(), requireEdit: true);
        AddStandardButtons();

        _status = AddFilterCombo("状態", Ui.Choices(Codes.TerminationStatuses));

        AddColumn("契約番号", nameof(LeaseTermination.ContractNo), 120);
        AddColumn("建物", nameof(LeaseTermination.BuildingName), 190);
        AddColumn("部屋", nameof(LeaseTermination.RoomNo), 70);
        AddColumn("入居者", nameof(LeaseTermination.PartnerName), 150);
        AddDateColumn("予告日", nameof(LeaseTermination.NoticeDate));
        AddDateColumn("退去日", nameof(LeaseTermination.MoveOutDate));
        AddColumn("解約理由", nameof(LeaseTermination.Reason), 180);
        AddMoneyColumn("敷金", nameof(LeaseTermination.DepositAmount));
        AddMoneyColumn("原状回復費", nameof(LeaseTermination.RestorationCost), 120);
        AddMoneyColumn("未収賃料", nameof(LeaseTermination.UnpaidAmount), 110);
        AddMoneyColumn("返還額", nameof(LeaseTermination.RefundAmount), 120);
        AddDateColumn("精算日", nameof(LeaseTermination.SettledDate));
        AddColumn("状態", nameof(LeaseTermination.StatusName), 100);
    }

    protected override void LoadData() => Bind(App.Rental.GetTerminations(Value(_status)));

    protected override void AfterBind() => HighlightRows<LeaseTermination>(t => t.IsAdditionalCharge);

    protected override void OnEditSelected()
    {
        var t = RequireSelection<LeaseTermination>();
        if (t is null || !RequireEdit()) return;

        var dialog = new EditDialog($"解約の編集 ({t.ContractNo})", 540);
        dialog.AddReadOnly("入居者", t.PartnerName);
        var notice = dialog.AddDate("予告日", t.NoticeDate);
        var moveOut = dialog.AddDate("退去日", t.MoveOutDate);
        var reason = dialog.AddText("解約理由", t.Reason);
        var deposit = dialog.AddNumber("敷金", t.DepositAmount);
        var restoration = dialog.AddNumber("原状回復費", t.RestorationCost);
        var unpaid = dialog.AddNumber("未収賃料", t.UnpaidAmount);
        var remarks = dialog.AddMemo("備考", t.Remarks, 60);

        if (!dialog.Ask(this)) return;

        t.NoticeDate = notice.Value.Date;
        t.MoveOutDate = moveOut.Value.Date;
        t.Reason = EditDialog.TextOf(reason);
        t.DepositAmount = deposit.Value;
        t.RestorationCost = restoration.Value;
        t.UnpaidAmount = unpaid.Value;
        t.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            App.Rental.RegisterTermination(t);
            App.Audit.Log("UPDATE", FeatureCode, "TERMINATION", t.TerminationId, t.ContractNo);
            SetStatus($"返還額 {t.CalcRefund():N0} 円" + (t.IsAdditionalCharge ? " (追加請求になります)" : ""));
        });
    }

    private void CompleteMoveOut()
    {
        var t = RequireSelection<LeaseTermination>();
        if (t is null || !RequireEdit()) return;

        if (!Ui.Confirm(this, $"{t.PartnerName} 様の退去を確定します。\n契約を解約済にし、部屋を原状回復中にします。")) return;

        Run(() =>
        {
            App.Rental.CompleteMoveOut(t.TerminationId);
            App.Audit.Log("MOVEOUT", FeatureCode, "TERMINATION", t.TerminationId, t.ContractNo);
        }, "退去を確定しました。原状回復が終わったら、部屋の状態を空室に戻してください。");
    }

    private void Settle()
    {
        var t = RequireSelection<LeaseTermination>();
        if (t is null || !RequireEdit()) return;

        var dialog = new EditDialog($"敷金精算 ({t.PartnerName})", 500);
        dialog.AddReadOnly("敷金", $"{t.DepositAmount:N0} 円");
        dialog.AddReadOnly("原状回復費", $"{t.RestorationCost:N0} 円");
        dialog.AddReadOnly("未収賃料", $"{t.UnpaidAmount:N0} 円");
        dialog.AddReadOnly("返還額", $"{t.CalcRefund():N0} 円" + (t.IsAdditionalCharge ? " (追加請求)" : ""));
        var date = dialog.AddDate("精算日", DateTime.Today);

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            App.Rental.SettleDeposit(t.TerminationId, date.Value.Date);
            App.Audit.Log("SETTLE", FeatureCode, "TERMINATION", t.TerminationId, t.ContractNo);
        }, "敷金精算を確定しました。");
    }
}
