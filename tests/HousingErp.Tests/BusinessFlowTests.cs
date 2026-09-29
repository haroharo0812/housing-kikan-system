using HousingErp.Core.Models;
using HousingErp.Core.Services;

namespace HousingErp.Tests;

/// <summary>
/// 5 事業の業務フローを、実際のデータベースを通して確認する。
/// 画面から行う操作と同じサービス呼び出しで、状態遷移と会計処理まで追う。
/// </summary>
[Collection("db")]
public class BusinessFlowTests
{
    private readonly DatabaseFixture _fx;

    public BusinessFlowTests(DatabaseFixture fx) => _fx = fx;

    private int AdminId => _fx.Master.GetUsers().First(u => u.LoginId == "admin").UserId;
    private string Unique => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    /*====================================================================
     * 承認ワークフロー
     *==================================================================*/

    [SkippableFact]
    public void 売買契約の承認段数は金額帯で変わる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var small = _fx.Approval.GetRoute("CONTRACT", "01", 20_000_000m);
        var large = _fx.Approval.GetRoute("CONTRACT", "01", 50_000_000m);

        Assert.Single(small);
        Assert.Equal("部門長承認", small[0].StepName);

        Assert.Equal(2, large.Count);
        Assert.Equal(new[] { "MANAGER", "ADMIN" }, large.Select(r => r.ApproverRole));
    }

    [SkippableFact]
    public void 境界の金額はちょうど上の金額帯に入る()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        Assert.Single(_fx.Approval.GetRoute("CONTRACT", "01", 29_999_999m));
        Assert.Equal(2, _fx.Approval.GetRoute("CONTRACT", "01", 30_000_000m).Count);
    }

    [SkippableFact]
    public void 事業別のルールが無い対象は事業共通のルールが使われる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        // 発注 (PURCHASE) は事業を問わないルールしか無い
        var route = _fx.Approval.GetRoute("PURCHASE", "05", 1_000_000m);

        Assert.Single(route);
        Assert.Null(route[0].SegmentCode);
    }

    /*====================================================================
     * ① 戸建住宅販売
     *==================================================================*/

    [SkippableFact]
    public void 戸建は契約から承認と資金計画と請求と入金までつながる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var suffix = Unique;
        var adminId = AdminId;

        // 買主を登録
        var buyerId = _fx.Master.SavePartner(new Partner
        {
            PartnerName = $"購入者{suffix}", PartnerType = "CUSTOMER", IsIndividual = true,
        });

        // 区画を登録
        var lotId = _fx.Housing.SaveLot(new HouseLot
        {
            LotNo = $"LOT-T{suffix}",
            LotName = $"テスト区画 {suffix}",
            SaleType = "BUILT",
            LandArea = 140m,
            BuildingArea = 105m,
            ListPrice = 50_000_000m,
            LandCost = 30_000_000m,
            BuildingBudget = 15_000_000m,
            Status = "SELLING",
        });

        // 契約 (総額 3,000万円未満 = 1 段階承認)
        var contract = new SalesContract
        {
            ContractDate = DateTime.Today,
            LotId = lotId,
            PartnerId = buyerId,
            ContractType = "SALE",
            LandPrice = 15_000_000m,
            BuildingPrice = 10_000_000m,
            OptionPrice = 0m,
            LoanAmount = 20_000_000m,
            PlannedHandover = DateTime.Today.AddMonths(6),
            Status = "DRAFT",
        };
        var contractId = _fx.Contracts.Save(contract, adminId);

        Assert.Equal(1_000_000m, contract.TaxAmount);
        Assert.Equal(26_000_000m, contract.TotalAmount);

        // 申請 → 承認待ち
        _fx.Contracts.Submit(contractId, adminId);
        Assert.Equal("PENDING", _fx.Contracts.Get(contractId)!.Status);

        var task = _fx.Approval.GetPendingTask("CONTRACT", contractId);
        Assert.NotNull(task);

        // 承認 → 契約は承認済、区画は契約済へ
        var outcome = _fx.Approval.Approve(task!.TaskId, adminId, "問題ありません");
        Assert.Equal(ApprovalOutcome.Completed, outcome);

        _fx.Contracts.ApplyApproval(contractId, outcome);
        Assert.Equal("APPROVED", _fx.Contracts.Get(contractId)!.Status);
        Assert.Equal("CONTRACTED", _fx.Housing.GetLot(lotId)!.Status);

        // 資金計画 (手付 10% / 着工 30% / 上棟 30% / 最終 30%)
        var count = _fx.Contracts.CreateStandardSchedule(contractId);
        Assert.Equal(4, count);

        var schedules = _fx.Contracts.GetSchedules(contractId);
        Assert.Equal(26_000_000m, schedules.Sum(s => s.PlannedAmount));
        Assert.Equal(2_600_000m, schedules[0].PlannedAmount);

        // 手付金を請求
        var invoiceId = _fx.Contracts.BillSchedule(schedules[0].ScheduleId, adminId);
        var invoice = _fx.Invoices.Get(invoiceId)!;

        Assert.Equal(2_600_000m, invoice.TotalAmount);
        Assert.Equal("OPEN", invoice.Status);
        Assert.Equal("BILLED", _fx.Contracts.GetSchedules(contractId)[0].Status);

        // 売上の仕訳が貸借一致で作られている
        Assert.NotNull(invoice.JournalId);
        var journal = _fx.Journals.Get(invoice.JournalId!.Value)!;
        Assert.True(journal.IsBalanced);

        // 入金 → 請求は入金済、資金計画も入金済へ
        _fx.Receipts.Create(new Receipt
        {
            ReceiptDate = DateTime.Today,
            PartnerId = buyerId,
            PayerName = $"購入者{suffix}",
            Amount = 2_600_000m,
            SegmentCode = "01",
        }, new[] { (invoiceId, 2_600_000m) }, adminId);

        Assert.Equal("PAID", _fx.Invoices.Get(invoiceId)!.Status);
        Assert.Equal("RECEIVED", _fx.Contracts.GetSchedules(contractId)[0].Status);
    }

    [SkippableFact]
    public void 工事は工程の実績で進捗率と状態が進む()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var constructionId = _fx.Constructions.Save(new Construction
        {
            ConstructionNo = $"CON-T{Unique}",
            SegmentCode = "01",
            ConstructionName = "テスト新築工事",
            PlannedStart = DateTime.Today,
            PlannedEnd = DateTime.Today.AddDays(120),
            BudgetAmount = 17_500_000m,
            Status = "PLAN",
        });

        Assert.Equal(8, _fx.Constructions.CreateStandardProgress(constructionId));

        var steps = _fx.Constructions.GetProgress(constructionId);
        _fx.Constructions.CompleteStep(steps[0].ProgressId, DateTime.Today, AdminId, "地盤改良は不要");

        var after = _fx.Constructions.Get(constructionId)!;
        Assert.Equal(10m, after.ProgressRate);
        Assert.Equal("STARTED", after.Status);
        Assert.NotNull(after.ActualStart);

        // 最終工程まで終われば完成
        foreach (var step in steps.Skip(1))
        {
            _fx.Constructions.CompleteStep(step.ProgressId, DateTime.Today, AdminId);
        }

        var completed = _fx.Constructions.Get(constructionId)!;
        Assert.Equal(100m, completed.ProgressRate);
        Assert.Equal("COMPLETED", completed.Status);
        Assert.NotNull(completed.ActualEnd);
    }

    [SkippableFact]
    public void 原価計上は工事の実際原価と買掛金に反映される()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var supplierId = _fx.Master.GetPartners("SUBCON").First().PartnerId;
        var constructionId = _fx.Constructions.Save(new Construction
        {
            ConstructionNo = $"CON-C{Unique}",
            SegmentCode = "01",
            ConstructionName = "原価テスト工事",
            BudgetAmount = 1_000_000m,
            Status = "STARTED",
        });

        _fx.Constructions.RegisterCost(new CostActual
        {
            CostDate = DateTime.Today,
            SegmentCode = "01",
            ConstructionId = constructionId,
            CostType = "OUTSOURCE",
            SupplierId = supplierId,
            Description = "基礎工事 出来高",
            Amount = 400_000m,
        }, AdminId);

        var construction = _fx.Constructions.Get(constructionId)!;
        Assert.Equal(400_000m, construction.ActualCost);

        var costs = _fx.Constructions.GetCosts(constructionId: constructionId);
        Assert.Single(costs);
        Assert.Equal(40_000m, costs[0].TaxAmount);           // 消費税が自動計算される
        Assert.NotNull(costs[0].PayableId);                  // 買掛金が立つ

        var payable = _fx.Payables.Search(partnerId: supplierId)
                          .First(p => p.PayableId == costs[0].PayableId);
        Assert.Equal(440_000m, payable.TotalAmount);
    }

    [SkippableFact]
    public void 用地の取得原価は区画へ面積按分され端数も残らない()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var suffix = Unique;
        var landId = _fx.Housing.SaveLand(new LandAcquisition
        {
            LandNo = $"LND-T{suffix}",
            LandName = $"按分テスト用地 {suffix}",
            LandArea = 300m,
            LandPrice = 100_000_000m,
            BrokerFee = 3_000_000m,
            OtherCost = 1_000_001m,   // 端数が出る金額にする
            Status = "SETTLED",
        }, AdminId);

        var lotIds = new[] { 100m, 100m, 100m }
            .Select((area, i) => _fx.Housing.SaveLot(new HouseLot
            {
                LotNo = $"LOT-A{suffix}-{i}",
                LotName = $"按分テスト区画{i}",
                LandId = landId,
                LandArea = area,
                Status = "PLAN",
            }))
            .ToList();

        Assert.Equal(3, _fx.Housing.AllocateLandCost(landId));

        var total = lotIds.Sum(id => _fx.Housing.GetLot(id)!.LandCost);
        Assert.Equal(104_000_001m, total);
    }

    /*====================================================================
     * ② 大型モール開発
     *==================================================================*/

    [SkippableFact]
    public void 開発プロジェクトの投資決裁は2段階の承認を通る()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var adminId = AdminId;
        var projectId = _fx.Development.SaveProject(new DevProject
        {
            ProjectNo = $"DEV-T{Unique}",
            ProjectName = "テストモール開発",
            TotalInvestment = 10_000_000_000m,
            TargetNoi = 700_000_000m,
            PlannedOpenDate = DateTime.Today.AddYears(2),
            Status = "PLAN",
        }, adminId);

        _fx.Development.SubmitProject(projectId, adminId);
        Assert.Equal("PENDING", _fx.Development.GetProject(projectId)!.Status);

        // 1 段目 : 事業部長
        var first = _fx.Approval.GetPendingTask("DEVELOP", projectId)!;
        Assert.Equal("事業部長承認", first.StepName);
        var outcome1 = _fx.Approval.Approve(first.TaskId, adminId);
        Assert.Equal(ApprovalOutcome.NextStep, outcome1);
        _fx.Development.ApplyProjectApproval(projectId, outcome1);
        Assert.Equal("PENDING", _fx.Development.GetProject(projectId)!.Status);

        // 2 段目 : 取締役会決議
        var second = _fx.Approval.GetPendingTask("DEVELOP", projectId)!;
        Assert.Equal("取締役会決議", second.StepName);
        var outcome2 = _fx.Approval.Approve(second.TaskId, adminId);
        Assert.Equal(ApprovalOutcome.Completed, outcome2);
        _fx.Development.ApplyProjectApproval(projectId, outcome2);

        Assert.Equal("APPROVED", _fx.Development.GetProject(projectId)!.Status);
        Assert.Equal(3, _fx.Approval.GetHistory("DEVELOP", projectId).Count);   // 申請 1 回 + 承認 2 回
    }

    [SkippableFact]
    public void 開発プロジェクトの標準フェーズは投資額で按分される()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var projectId = _fx.Development.SaveProject(new DevProject
        {
            ProjectNo = $"DEV-P{Unique}",
            ProjectName = "フェーズテスト",
            TotalInvestment = 1_000_000_000m,
            PlannedOpenDate = DateTime.Today.AddYears(3),
            Status = "PLAN",
        }, AdminId);

        Assert.Equal(7, _fx.Development.CreateStandardPhases(projectId));

        var phases = _fx.Development.GetPhases(projectId);
        Assert.Equal(1_000_000_000m, phases.Sum(p => p.BudgetAmount));
        Assert.Equal("用地取得", phases[0].PhaseName);
        Assert.Equal(420_000_000m, phases[0].BudgetAmount);

        // 二重に作らない
        Assert.Equal(0, _fx.Development.CreateStandardPhases(projectId));
    }

    [SkippableFact]
    public void テナント売上の報告で歩合賃料が確定する()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var contract = _fx.Development.GetTenantContracts(status: "ACTIVE")
                          .First(c => c.IsPercentageRent);
        var ym = DateTime.Today.AddMonths(-2).ToString("yyyyMM");

        // 売上が小さい月は固定賃料 (最低保証) のまま
        var lowRent = _fx.Development.ReportSales(contract.TenantContractId, ym, 1_000_000m);
        Assert.Equal(Math.Max(contract.MinGuaranteeRent, 0m), lowRent);

        // 売上が伸びれば歩合賃料
        var highSales = contract.BaseRent * 100;
        var highRent = _fx.Development.ReportSales(contract.TenantContractId, ym, highSales);
        Assert.Equal(Math.Round(highSales * contract.SalesRatePct / 100m, 0), highRent);

        // 同じ月の報告は上書きされ、行が増えない
        var rows = _fx.Development.GetTenantSales(ym, contract.TenantContractId);
        Assert.Single(rows);
    }

    /*====================================================================
     * ③ 賃貸
     *==================================================================*/

    [SkippableFact]
    public void 月次賃料の請求は家賃を非課税駐車場を課税として起票する()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var lease = _fx.Rental.GetLeases(status: "ACTIVE").First(l => l.ParkingFee > 0);
        var ym = DateTime.Today.AddMonths(-6).ToString("yyyyMM");

        _fx.Rental.CreateMonthlyBillings(ym, DateTime.Today.AddMonths(-6), AdminId);

        var invoice = _fx.Invoices
            .Search(segmentCode: "03", billingYm: ym, partnerId: lease.PartnerId)
            .First();
        var full = _fx.Invoices.Get(invoice.InvoiceId)!;

        // 駐車場代にだけ消費税が乗る
        Assert.Equal(TaxCalculator.TaxOf(lease.ParkingFee, 0.10m), full.TaxAmount);
        Assert.Equal(lease.MonthlyTotal, full.SubTotal);
    }

    [SkippableFact]
    public void 月次請求は同じ月に二重で作られない()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var ym = DateTime.Today.AddMonths(-7).ToString("yyyyMM");
        var invoiceDate = DateTime.Today.AddMonths(-7);

        _fx.Rental.CreateMonthlyBillings(ym, invoiceDate, AdminId);
        var afterFirst = _fx.Invoices.Search(segmentCode: "03", billingYm: ym).Count;

        // 2 回目は 1 件も作られない (既に請求済みの契約は飛ばす)
        Assert.Equal(0, _fx.Rental.CreateMonthlyBillings(ym, invoiceDate, AdminId));
        Assert.Equal(afterFirst, _fx.Invoices.Search(segmentCode: "03", billingYm: ym).Count);
        Assert.True(afterFirst > 0, "契約中の部屋ぶんの請求が作られているはず");
    }

    [SkippableFact]
    public void 入居申込を否決すると部屋は空室に戻る()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var room = _fx.Rental.GetRooms(status: "VACANT").First();

        var applicationId = _fx.Rental.SaveApplication(new RentalApplication
        {
            RoomId = room.RoomId,
            ApplicantName = $"審査テスト{Unique}",
            ApplicationDate = DateTime.Today,
            DesiredMoveIn = DateTime.Today.AddMonths(1),
            AnnualIncome = 2_000_000m,
            ScreeningResult = "PENDING",
        });

        // 申込中は他へ案内しないよう「申込あり」になる
        Assert.Equal("RESERVED", _fx.Rental.GetRooms().First(r => r.RoomId == room.RoomId).Status);

        _fx.Rental.Screen(applicationId, passed: false, note: "収入基準を満たさないため", userId: AdminId);

        Assert.Equal("VACANT", _fx.Rental.GetRooms().First(r => r.RoomId == room.RoomId).Status);
        var app = _fx.Rental.GetApplications().First(a => a.ApplicationId == applicationId);
        Assert.Equal("REJECTED", app.ScreeningResult);
    }

    [SkippableFact]
    public void 家賃負担率が高い入居者は審査メモに記録される()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var room = _fx.Rental.GetRooms(status: "VACANT").First();
        var applicationId = _fx.Rental.SaveApplication(new RentalApplication
        {
            RoomId = room.RoomId,
            ApplicantName = $"負担率テスト{Unique}",
            ApplicationDate = DateTime.Today,
            AnnualIncome = room.Rent * 12 * 2,   // 家賃負担率 50%
            ScreeningResult = "PENDING",
        });

        _fx.Rental.Screen(applicationId, passed: true, note: "保証会社の審査を通過。", userId: AdminId);

        var app = _fx.Rental.GetApplications().First(a => a.ApplicationId == applicationId);
        Assert.Contains("家賃負担率", app.ScreeningNote);
        Assert.Equal(50.0m, app.RentBurdenRate);
    }

    [SkippableFact]
    public void 解約すると契約は解約済になり部屋は原状回復中になる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var lease = _fx.Rental.GetLeases(status: "ACTIVE").Last();

        var terminationId = _fx.Rental.RegisterTermination(new LeaseTermination
        {
            LeaseId = lease.LeaseId,
            NoticeDate = DateTime.Today,
            MoveOutDate = DateTime.Today.AddDays(30),
            Reason = "テスト解約",
            RestorationCost = 50_000m,
        });

        _fx.Rental.CompleteMoveOut(terminationId);

        Assert.Equal("TERMINATED", _fx.Rental.GetLease(lease.LeaseId)!.Status);
        Assert.Equal("REPAIR", _fx.Rental.GetRooms().First(r => r.RoomId == lease.RoomId).Status);

        _fx.Rental.SettleDeposit(terminationId, DateTime.Today.AddDays(45));
        var settled = _fx.Rental.GetTerminations().First(t => t.TerminationId == terminationId);

        Assert.Equal("SETTLED", settled.Status);
        Assert.Equal(lease.DepositAmount - 50_000m, settled.RefundAmount);
    }

    /*====================================================================
     * ④ 高齢者施設
     *==================================================================*/

    [SkippableFact]
    public void 施設の月次請求は家賃と管理費と食費と介護自己負担で税区分が分かれる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var ym = DateTime.Today.AddMonths(-8).ToString("yyyyMM");
        var contract = _fx.Care.GetContracts(status: "ACTIVE").First(c => c.BillingPartnerId is not null);

        // サービス利用を 1 件入れてから請求する
        var service = _fx.Master.GetCareServices().First(s => s.ServiceCode == "CS-BATH");
        _fx.Care.RegisterUsage(contract.CareContractId, service.CareServiceId,
                               new DateTime(int.Parse(ym[..4]), int.Parse(ym[4..]), 10), 1, AdminId);

        _fx.Care.CreateMonthlyInvoices(ym, DateTime.Today.AddMonths(-8), AdminId);

        var invoice = _fx.Invoices
            .Search(segmentCode: "04", billingYm: ym, partnerId: contract.BillingPartnerId)
            .First();
        var full = _fx.Invoices.Get(invoice.InvoiceId)!;
        var taxes = _fx.Master.GetTaxClasses().ToDictionary(t => t.TaxClassId, t => t.TaxClassCode);

        var codes = full.Lines.Select(l => taxes[l.TaxClassId!.Value]).ToList();
        Assert.Contains("TFREE", codes);   // 家賃 : 非課税
        Assert.Contains("T10", codes);     // 管理費 : 課税 10%
        Assert.Contains("T08", codes);     // 食費 : 軽減税率 8%
        Assert.Contains("T00", codes);     // 介護サービス自己負担 : 不課税

        var expectedTax = TaxCalculator.TaxOf(contract.CommonFee, 0.10m)
                        + TaxCalculator.TaxOf(contract.MealFee, 0.08m);
        Assert.Equal(expectedTax, full.TaxAmount);
    }

    [SkippableFact]
    public void 介護サービスの自己負担額は入居者の負担割合で決まる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var contract = _fx.Care.GetContracts(status: "ACTIVE").First();
        var service = _fx.Master.GetCareServices().First(s => s.ServiceCode == "CS-FUNC");
        var ym = DateTime.Today.AddMonths(-9);

        var usageId = _fx.Care.RegisterUsage(contract.CareContractId, service.CareServiceId,
                                             new DateTime(ym.Year, ym.Month, 5), 1, AdminId);

        var usage = _fx.Care.GetUsages(ym.ToString("yyyyMM"), contract.CareContractId)
                       .First(u => u.UsageId == usageId);

        Assert.Equal(service.UnitPoint * 10 * contract.CopayRate, usage.Amount);
        Assert.Equal(service.UnitPoint, usage.Points);

        _fx.Care.DeleteUsage(usageId);
    }

    [SkippableFact]
    public void 退居すると居室は空きに戻り入居者は退去扱いになる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var contract = _fx.Care.GetContracts(status: "ACTIVE").Last();

        _fx.Care.MoveOut(contract.CareContractId, DateTime.Today);

        Assert.Equal("TERMINATED", _fx.Care.GetContract(contract.CareContractId)!.Status);
        Assert.Equal("VACANT", _fx.Care.GetRooms().First(r => r.CareRoomId == contract.CareRoomId).Status);
        Assert.Equal("LEFT", _fx.Care.GetResident(contract.ResidentId)!.Status);
    }

    /*====================================================================
     * ⑤ アフター定期メンテナンス
     *==================================================================*/

    [SkippableFact]
    public void 引渡しから物件台帳と保証と点検予定がまとめて作られる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var suffix = Unique;
        var adminId = AdminId;

        var buyerId = _fx.Master.SavePartner(new Partner
        {
            PartnerName = $"引渡テスト{suffix}", PartnerType = "CUSTOMER", IsIndividual = true,
        });

        var lotId = _fx.Housing.SaveLot(new HouseLot
        {
            LotNo = $"LOT-H{suffix}",
            LotName = $"引渡テスト区画 {suffix}",
            Address = "東京都立川市テスト町1-1",
            BuildingArea = 105.2m,
            FloorPlan = "4LDK",
            ListPrice = 50_000_000m,
            Status = "BUILDING",
        });

        var contract = new SalesContract
        {
            ContractDate = DateTime.Today.AddMonths(-6),
            LotId = lotId,
            PartnerId = buyerId,
            LandPrice = 30_000_000m,
            BuildingPrice = 18_000_000m,
            Status = "APPROVED",
        };
        var contractId = _fx.Contracts.Save(contract, adminId);

        var handoverId = _fx.Contracts.RegisterHandover(new Handover
        {
            ContractId = contractId,
            LotId = lotId,
            HandoverDate = DateTime.Today.AddMonths(-13),   // 1年点検が過ぎた時点
            InspectionDate = DateTime.Today.AddMonths(-13).AddDays(-7),
            StaffUserId = adminId,
            KeyCount = 3,
            Status = "DONE",
        });

        Assert.Equal("DELIVERED", _fx.Contracts.Get(contractId)!.Status);
        Assert.Equal("DELIVERED", _fx.Housing.GetLot(lotId)!.Status);

        var propertyId = _fx.After.RegisterDeliveredProperty(handoverId, adminId);
        var property = _fx.After.GetProperty(propertyId)!;

        Assert.Equal(13, property.ElapsedMonths);
        Assert.Equal(6, _fx.After.GetWarranties(propertyId).Count);
        Assert.Equal(6, _fx.After.GetInspections(propertyId: propertyId).Count);

        // 同じ引渡しを二度登録しても増えない
        Assert.Equal(propertyId, _fx.After.RegisterDeliveredProperty(handoverId, adminId));
        Assert.Equal(0, _fx.After.GenerateInspectionSchedule(propertyId));

        // 構造の保証は 10 年、設備は 2 年
        var warranties = _fx.After.GetWarranties(propertyId);
        var structure = warranties.First(w => w.WarrantyName.Contains("構造"));
        var equipment = warranties.First(w => w.WarrantyName.Contains("設備"));
        Assert.Equal(property.DeliveryDate.AddYears(10), structure.EndDate);
        Assert.Equal(property.DeliveryDate.AddYears(2), equipment.EndDate);

        // 1年点検は予定日を過ぎているので期日超過として拾える
        var overdue = _fx.After.GetInspections(propertyId: propertyId, overdueOnly: true);
        Assert.Contains(overdue, i => i.PlanName == "1年点検");
    }

    [SkippableFact]
    public void 点検の実施で要是正の件数が記録され不具合につながる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var adminId = AdminId;
        var inspection = _fx.After.GetInspections(status: "SCHEDULED").First();

        var items = AfterService.StandardCheckParts
            .Select((part, i) => new InspectionItem
            {
                PartName = part,
                CheckResult = i == 3 ? "NG" : "OK",
                Note = i == 3 ? "クロスの継ぎ目に隙間" : null,
            })
            .ToList();

        var ngCount = _fx.After.CompleteInspection(inspection.InspectionId, DateTime.Today, adminId,
                                                   items, "指摘 1 件。補修手配済み。");

        Assert.Equal(1, ngCount);

        var done = _fx.After.GetInspection(inspection.InspectionId)!;
        Assert.Equal("DONE", done.Status);
        Assert.Equal(1, done.DefectFound);
        Assert.Equal(7, done.Items.Count);
        Assert.Single(done.Items, i => i.IsNg);
    }

    [SkippableFact]
    public void 保証期間内の不具合は無償対応として登録される()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        // 引渡しから 1 年未満の物件 (設備保証 2 年が有効)
        var property = _fx.After.GetProperties().First(p => p.ElapsedMonths < 12);
        var equipment = _fx.Master.GetWarrantyTypes().First(w => w.WarrantyCode == "W-EQUIP");

        var defectId = _fx.After.RegisterDefect(new Defect
        {
            PropertyId = property.PropertyId,
            ReceivedDate = DateTime.Today,
            ReceiveType = "CALL",
            PartName = "給排水設備",
            Description = "洗面台の混合水栓から水漏れ",
            Severity = "HIGH",
            WarrantyTypeId = equipment.WarrantyTypeId,
            ReceivedBy = AdminId,
            ChargeUserId = AdminId,
        });

        var defect = _fx.After.GetDefect(defectId)!;

        Assert.True(defect.IsWarranty);
        Assert.Equal("無償 (保証内)", defect.ChargeName);
        Assert.Equal(DateTime.Today.AddDays(3), defect.DueDate);   // 緊急度「高」は 3 日
    }

    [SkippableFact]
    public void 保証が切れた部位の不具合は有償対応になる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        // 引渡しから 3 年以上経った物件 (設備保証 2 年は満了)
        var property = _fx.After.GetProperties().First(p => p.ElapsedMonths > 36);
        var equipment = _fx.Master.GetWarrantyTypes().First(w => w.WarrantyCode == "W-EQUIP");

        var defectId = _fx.After.RegisterDefect(new Defect
        {
            PropertyId = property.PropertyId,
            ReceivedDate = DateTime.Today,
            ReceiveType = "WEB",
            PartName = "給排水設備",
            Description = "浴室換気扇から異音",
            Severity = "LOW",
            WarrantyTypeId = equipment.WarrantyTypeId,
            ReceivedBy = AdminId,
        });

        var defect = _fx.After.GetDefect(defectId)!;

        Assert.False(defect.IsWarranty);
        Assert.Equal("有償", defect.ChargeName);
        Assert.Equal(DateTime.Today.AddDays(30), defect.DueDate);   // 緊急度「低」は 30 日
    }

    [SkippableFact]
    public void 有償の補修工事は完了時に請求が起票される()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var adminId = AdminId;
        var property = _fx.After.GetProperties().First(p => p.ElapsedMonths > 36);
        var subconId = _fx.Master.GetPartners("SUBCON").First().PartnerId;

        var defectId = _fx.After.RegisterDefect(new Defect
        {
            PropertyId = property.PropertyId,
            ReceivedDate = DateTime.Today,
            ReceiveType = "CALL",
            PartName = "内装仕上げ",
            Description = "建具の調整",
            Severity = "MIDDLE",
            ReceivedBy = adminId,
        });

        var repairId = _fx.After.SaveRepair(new RepairOrder
        {
            DefectId = defectId,
            PropertyId = property.PropertyId,
            OrderDate = DateTime.Today,
            SubconId = subconId,
            Description = "建具の調整および金物交換",
            PlannedDate = DateTime.Today.AddDays(7),
            IsChargeable = true,
            EstimateAmount = 40_000m,
            BillingAmount = 44_000m,
            Status = "APPROVED",
            ChargeUserId = adminId,
        }, adminId);

        // 補修工事を作ると、元の不具合は補修中になる
        Assert.Equal("REPAIRING", _fx.After.GetDefect(defectId)!.Status);

        var invoiceId = _fx.After.CompleteRepair(repairId, DateTime.Today.AddDays(7), 35_000m, adminId);

        Assert.NotNull(invoiceId);
        var invoice = _fx.Invoices.Get(invoiceId!.Value)!;
        Assert.Equal(44_000m, invoice.SubTotal);
        Assert.Equal(4_400m, invoice.TaxAmount);
        Assert.Equal("05", invoice.SegmentCode);

        var repair = _fx.After.GetRepair(repairId)!;
        Assert.Equal("COMPLETED", repair.Status);
        Assert.Equal(9_000m, repair.GrossProfit);           // 44,000 - 35,000
        Assert.Equal("DONE", _fx.After.GetDefect(defectId)!.Status);
    }

    [SkippableFact]
    public void 無償の補修工事では請求が起票されない()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var adminId = AdminId;
        var property = _fx.After.GetProperties().First();

        var repairId = _fx.After.SaveRepair(new RepairOrder
        {
            PropertyId = property.PropertyId,
            OrderDate = DateTime.Today,
            Description = "保証範囲内のクロス補修",
            IsChargeable = false,
            BillingAmount = 0m,
            Status = "APPROVED",
            ChargeUserId = adminId,
        }, adminId);

        var invoiceId = _fx.After.CompleteRepair(repairId, DateTime.Today, 18_000m, adminId);

        Assert.Null(invoiceId);
        Assert.Equal(-18_000m, _fx.After.GetRepair(repairId)!.GrossProfit);
    }

    /*====================================================================
     * 会計・ダッシュボード
     *==================================================================*/

    [SkippableFact]
    public void すべての仕訳は貸借が一致している()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var diff = _fx.Db.Scalar(
            """
            SELECT ISNULL(SUM(CASE WHEN DebitCredit = N'D' THEN Amount ELSE -Amount END), 0)
            FROM dbo.t_journal_line
            """);

        Assert.Equal(0m, Convert.ToDecimal(diff));
    }

    [SkippableFact]
    public void 一部入金の請求は一部入金の状態になる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var adminId = AdminId;
        var partnerId = _fx.Master.GetPartners("CUSTOMER").First().PartnerId;
        var tax10 = _fx.Master.GetTaxClasses().First(t => t.TaxClassCode == "T10");

        var invoice = new Invoice
        {
            InvoiceDate = DateTime.Today,
            SegmentCode = "05",
            SourceType = "OTHER",
            PartnerId = partnerId,
            Subject = $"一部入金テスト {Unique}",
        };
        invoice.Lines.Add(new InvoiceLine
        {
            ItemName = "テスト", Quantity = 1, UnitPrice = 100_000m, Amount = 100_000m,
            TaxClassId = tax10.TaxClassId,
        });

        var invoiceId = _fx.Invoices.Create(invoice, adminId);
        Assert.Equal(110_000m, _fx.Invoices.Get(invoiceId)!.TotalAmount);

        _fx.Receipts.Create(new Receipt
        {
            ReceiptDate = DateTime.Today, PartnerId = partnerId, Amount = 50_000m, SegmentCode = "05",
        }, new[] { (invoiceId, 50_000m) }, adminId);

        var partial = _fx.Invoices.Get(invoiceId)!;
        Assert.Equal("PARTIAL", partial.Status);
        Assert.Equal(60_000m, partial.UnpaidAmount);

        _fx.Receipts.Create(new Receipt
        {
            ReceiptDate = DateTime.Today, PartnerId = partnerId, Amount = 60_000m, SegmentCode = "05",
        }, new[] { (invoiceId, 60_000m) }, adminId);

        Assert.Equal("PAID", _fx.Invoices.Get(invoiceId)!.Status);
    }

    [SkippableFact]
    public void 入金を取り消すと請求は未入金に戻る()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var adminId = AdminId;
        var partnerId = _fx.Master.GetPartners("CUSTOMER").First().PartnerId;
        var noTax = _fx.Master.GetTaxClasses().First(t => t.TaxClassCode == "T00");

        var invoice = new Invoice
        {
            InvoiceDate = DateTime.Today, SegmentCode = "05", SourceType = "OTHER",
            PartnerId = partnerId, Subject = $"入金取消テスト {Unique}",
        };
        invoice.Lines.Add(new InvoiceLine
        {
            ItemName = "テスト", Quantity = 1, UnitPrice = 30_000m, Amount = 30_000m, TaxClassId = noTax.TaxClassId,
        });
        var invoiceId = _fx.Invoices.Create(invoice, adminId);

        var receiptId = _fx.Receipts.Create(new Receipt
        {
            ReceiptDate = DateTime.Today, PartnerId = partnerId, Amount = 30_000m, SegmentCode = "05",
        }, new[] { (invoiceId, 30_000m) }, adminId);

        Assert.Equal("PAID", _fx.Invoices.Get(invoiceId)!.Status);

        _fx.Receipts.Cancel(receiptId);

        var reverted = _fx.Invoices.Get(invoiceId)!;
        Assert.Equal("OPEN", reverted.Status);
        Assert.Equal(0m, reverted.ReceivedAmount);
    }

    [SkippableFact]
    public void 入金額を指定しなければ古い請求から自動で消し込む()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var adminId = AdminId;
        var partner = _fx.Master.SavePartner(new Partner
        {
            PartnerName = $"自動消込{Unique}", PartnerType = "CUSTOMER", IsIndividual = true,
        });
        var noTax = _fx.Master.GetTaxClasses().First(t => t.TaxClassCode == "T00");

        var ids = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            var invoice = new Invoice
            {
                InvoiceDate = DateTime.Today.AddMonths(-3 + i),
                DueDate = DateTime.Today.AddMonths(-3 + i),
                SegmentCode = "03", SourceType = "OTHER", PartnerId = partner,
                Subject = $"自動消込テスト {i + 1}",
            };
            invoice.Lines.Add(new InvoiceLine
            {
                ItemName = "賃料", Quantity = 1, UnitPrice = 100_000m, Amount = 100_000m,
                TaxClassId = noTax.TaxClassId,
            });
            ids.Add(_fx.Invoices.Create(invoice, adminId));
        }

        // 2 件分ちょうどの入金 → 古い 2 件が消え、3 件目は残る
        _fx.Receipts.Create(new Receipt
        {
            ReceiptDate = DateTime.Today, PartnerId = partner, Amount = 200_000m, SegmentCode = "03",
        }, applications: null, createdBy: adminId);

        Assert.Equal("PAID", _fx.Invoices.Get(ids[0])!.Status);
        Assert.Equal("PAID", _fx.Invoices.Get(ids[1])!.Status);
        Assert.Equal("OPEN", _fx.Invoices.Get(ids[2])!.Status);
    }

    [SkippableFact]
    public void 滞納一覧には期日を過ぎた未入金だけが並ぶ()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var arrears = _fx.Invoices.GetArrears();

        Assert.All(arrears, a =>
        {
            Assert.True(a.UnpaidAmount > 0);
            Assert.True(a.OverdueDays >= 1);
            Assert.True(a.DueDate < DateTime.Today);
        });
    }

    [SkippableFact]
    public void ダッシュボードは5事業の指標を返す()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var kpis = _fx.Dashboard.GetKpis();

        foreach (var category in new[] { "① 戸建", "② モール", "③ 賃貸", "④ 施設", "⑤ アフター", "会計" })
        {
            Assert.Contains(kpis, k => k.Category == category);
        }
    }

    [SkippableFact]
    public void セグメント別の集計は5事業ぶん返る()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var pl = _fx.Dashboard.GetSegmentPl();

        Assert.Equal(5, pl.Count);
        Assert.All(pl, p => Assert.Equal(p.SalesAmount - p.CostAmount, p.GrossProfit));
    }

    [SkippableFact]
    public void やること一覧は期日超過を先頭に並べる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var todos = _fx.Dashboard.GetTodos(AdminId, "ADMIN");

        Assert.NotEmpty(todos);

        var firstNotOverdue = todos.FindIndex(t => !t.IsOverdue);
        if (firstNotOverdue >= 0)
        {
            Assert.DoesNotContain(todos.Skip(firstNotOverdue), t => t.IsOverdue);
        }
    }

    [SkippableFact]
    public void 試算表の借方合計と貸方合計は一致する()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var rows = _fx.Journals.TrialBalance(DateTime.Today.AddYears(-3), DateTime.Today.AddYears(1));

        Assert.NotEmpty(rows);
        Assert.Equal(rows.Sum(r => r.Debit), rows.Sum(r => r.Credit));
    }
}
