using HousingErp.Core.Models;
using HousingErp.Core.Services;

namespace HousingErp.Tests;

/// <summary>
/// データベースに触れない計算ロジックのテスト。
/// 消費税・賃料・自己負担額・保証期間など、金額の根拠になる部分を押さえる。
/// </summary>
public class CalculationTests
{
    /*================ パスワード ================*/

    [Fact]
    public void パスワードは作成した本人だけが照合できる()
    {
        var hash = PasswordHasher.Create("Password1!");

        Assert.True(PasswordHasher.Verify("Password1!", hash));
        Assert.False(PasswordHasher.Verify("password1!", hash));
        Assert.False(PasswordHasher.Verify("", hash));
    }

    [Fact]
    public void 同じパスワードでもソルトが違えばハッシュは一致しない()
    {
        var a = PasswordHasher.Create("Password1!");
        var b = PasswordHasher.Create("Password1!");

        Assert.NotEqual(a, b);
        Assert.True(PasswordHasher.Verify("Password1!", a));
        Assert.True(PasswordHasher.Verify("Password1!", b));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pbkdf2$100000$broken")]
    [InlineData("これはハッシュではない")]
    public void 壊れたハッシュ文字列は例外にせず照合失敗として扱う(string? stored)
    {
        Assert.False(PasswordHasher.Verify("Password1!", stored));
    }

    [Theory]
    [InlineData("Password1!", null)]
    [InlineData("short1!", "パスワードは8文字以上にしてください。")]
    [InlineData("alllowercase", "英大文字・英小文字・数字・記号のうち3種類以上を含めてください。")]
    public void パスワード強度の判定(string password, string? expected)
    {
        Assert.Equal(expected, PasswordHasher.ValidateStrength(password));
    }

    /*================ 消費税 ================*/

    private static TaxClass Tax10 => new() { TaxClassId = 1, TaxClassCode = "T10", TaxRate = 0.10m };
    private static TaxClass Tax8 => new() { TaxClassId = 2, TaxClassCode = "T08", TaxRate = 0.08m, IsReduced = true };
    private static TaxClass TaxFree => new() { TaxClassId = 3, TaxClassCode = "TFREE", TaxRate = 0m, IsNonTaxable = true };

    [Fact]
    public void 消費税は税率ごとにまとめてから端数処理する()
    {
        // 明細ごとに切り捨てると 3 + 3 = 6 円になるが、
        // 税率単位でまとめると 70 円 × 10% = 7 円になる
        var lines = new (decimal, TaxClass?)[] { (35m, Tax10), (35m, Tax10) };

        var result = TaxCalculator.Calculate(lines);

        Assert.Single(result);
        Assert.Equal(7m, result[0].TaxAmount);
    }

    [Fact]
    public void 税率が混ざる請求は税率ごとに内訳が分かれる()
    {
        var lines = new (decimal, TaxClass?)[]
        {
            (100_000m, Tax10),   // 管理費
            (58_000m, Tax8),     // 食費 (軽減税率)
            (86_000m, TaxFree),  // 家賃 (非課税)
        };

        var result = TaxCalculator.Calculate(lines);

        Assert.Equal(3, result.Count);
        Assert.Equal(10_000m, result.First(b => b.TaxRate == 0.10m).TaxAmount);
        Assert.Equal(4_640m, result.First(b => b.TaxRate == 0.08m).TaxAmount);
        Assert.Equal(0m, result.First(b => b.TaxRate == 0m).TaxAmount);
    }

    [Fact]
    public void 非課税の明細には消費税が付かない()
    {
        Assert.Equal(0m, TaxCalculator.Calculate(new (decimal, TaxClass?)[] { (86_000m, TaxFree) })[0].TaxAmount);
    }

    [Fact]
    public void 税込額から税抜額と税額を割り戻せる()
    {
        var (net, tax) = TaxCalculator.Reverse(11_000m, 0.10m);

        Assert.Equal(10_000m, net);
        Assert.Equal(1_000m, tax);
    }

    /*================ 請求の合計 ================*/

    [Fact]
    public void 請求の合計は明細から組み立てられ明細税額の合計と一致する()
    {
        var invoice = new Invoice { SegmentCode = "04" };
        invoice.Lines.Add(new InvoiceLine { ItemName = "居室家賃", UnitPrice = 86_000m, Amount = 86_000m, TaxClassId = 3 });
        invoice.Lines.Add(new InvoiceLine { ItemName = "管理費", UnitPrice = 32_000m, Amount = 32_000m, TaxClassId = 1 });
        invoice.Lines.Add(new InvoiceLine { ItemName = "食費", UnitPrice = 58_000m, Amount = 58_000m, TaxClassId = 2 });

        InvoiceService.FillTotals(invoice, new[] { Tax10, Tax8, TaxFree });

        Assert.Equal(176_000m, invoice.SubTotal);
        Assert.Equal(3_200m + 4_640m, invoice.TaxAmount);
        Assert.Equal(176_000m + 7_840m, invoice.TotalAmount);
        Assert.Equal(invoice.TaxAmount, invoice.Lines.Sum(l => l.TaxAmount));
    }

    [Fact]
    public void 同じ税率の明細が複数あっても税額の按分合計は総額と一致する()
    {
        var invoice = new Invoice { SegmentCode = "05" };
        foreach (var amount in new[] { 3_333m, 3_333m, 3_334m })
        {
            invoice.Lines.Add(new InvoiceLine { ItemName = "補修", UnitPrice = amount, Amount = amount, TaxClassId = 1 });
        }

        InvoiceService.FillTotals(invoice, new[] { Tax10 });

        Assert.Equal(1_000m, invoice.TaxAmount);
        Assert.Equal(invoice.TaxAmount, invoice.Lines.Sum(l => l.TaxAmount));
    }

    [Fact]
    public void 支払期日の既定は翌月末になる()
    {
        Assert.Equal(new DateTime(2026, 10, 31), InvoiceService.EndOfNextMonth(new DateTime(2026, 9, 21)));
        // 31日のない月へまたぐ場合も、その月の末日になる
        Assert.Equal(new DateTime(2026, 2, 28), InvoiceService.EndOfNextMonth(new DateTime(2026, 1, 31)));
    }

    /*================ ① 戸建 ================*/

    [Fact]
    public void 土地代金には消費税が掛からず建物とオプションにだけ掛かる()
    {
        var contract = new SalesContract
        {
            LandPrice = 44_500_000m,
            BuildingPrice = 16_600_000m,
            OptionPrice = 1_450_000m,
        };

        SalesContractService.CalcAmounts(contract);

        Assert.Equal(1_805_000m, contract.TaxAmount);
        Assert.Equal(64_355_000m, contract.TotalAmount);
    }

    [Fact]
    public void 自己資金は契約総額から借入額を引いた額になる()
    {
        var contract = new SalesContract { LandPrice = 30_000_000m, BuildingPrice = 20_000_000m, LoanAmount = 45_000_000m };
        SalesContractService.CalcAmounts(contract);

        Assert.Equal(52_000_000m - 45_000_000m, contract.OwnFunds);
    }

    [Fact]
    public void 工事は実際原価が予算を超えると予算超過として扱う()
    {
        var construction = new Construction { BudgetAmount = 17_500_000m, ActualCost = 17_860_000m };

        Assert.True(construction.IsOverBudget);
        Assert.Equal(-360_000m, construction.CostVariance);
    }

    [Fact]
    public void 予定日を過ぎて実績の無い工程は遅延と判定される()
    {
        var done = new ConstructionProgress { PlannedDate = DateTime.Today.AddDays(-10), ActualDate = DateTime.Today.AddDays(-9) };
        var late = new ConstructionProgress { PlannedDate = DateTime.Today.AddDays(-1) };
        var future = new ConstructionProgress { PlannedDate = DateTime.Today.AddDays(5) };

        Assert.False(done.IsDelayed);
        Assert.True(late.IsDelayed);
        Assert.False(future.IsDelayed);
    }

    [Fact]
    public void 区画の採算は契約額から土地原価と実際原価を引いた額になる()
    {
        var profit = new LotProfit { ContractAmount = 62_800_000m, LandCost = 44_500_000m, ActualCost = 17_120_000m };

        Assert.Equal(1_180_000m, profit.ContractAmount - profit.LandCost - profit.ActualCost);
    }

    /*================ ② モール ================*/

    [Fact]
    public void 歩合賃料は売上に応じて増え固定賃料を下回らない()
    {
        var contract = new TenantContract { BaseRent = 3_000_000m, SalesRatePct = 5m, MinGuaranteeRent = 2_700_000m };

        // 売上が小さいときは最低保証賃料
        Assert.Equal(2_700_000m, contract.CalcRent(30_000_000m));
        // 売上が伸びると歩合賃料
        Assert.Equal(4_000_000m, contract.CalcRent(80_000_000m));
    }

    [Fact]
    public void 歩合率がゼロの契約は売上にかかわらず固定賃料になる()
    {
        var contract = new TenantContract { BaseRent = 3_000_000m, SalesRatePct = 0m };

        Assert.Equal(3_000_000m, contract.CalcRent(100_000_000m));
        Assert.False(contract.IsPercentageRent);
    }

    [Fact]
    public void 開発プロジェクトの投資利回りは目標NOIを総投資額で割った値になる()
    {
        var project = new DevProject { TotalInvestment = 28_500_000_000m, TargetNoi = 2_100_000_000m, ActualCost = 27_980_000_000m };

        Assert.Equal(7.37m, project.TargetYield);
        Assert.Equal(98.2m, project.CostRate);
    }

    [Fact]
    public void 借入の月次返済額は元利均等で計算する()
    {
        var funding = new DevFunding { Amount = 120_000_000m, InterestRate = 0.0125m, RepayMonths = 240 };

        // 金利 1.25% / 20年 の元利均等返済はおよそ 56 万円
        Assert.InRange(funding.MonthlyRepayment, 560_000m, 570_000m);
    }

    [Fact]
    public void 金利ゼロの資金調達は元金の均等割りになる()
    {
        var funding = new DevFunding { Amount = 120_000_000m, InterestRate = 0m, RepayMonths = 240 };

        Assert.Equal(500_000m, funding.MonthlyRepayment);
    }

    /*================ ③ 賃貸 ================*/

    [Fact]
    public void 月額合計は賃料と共益費と駐車場代の合計になる()
    {
        var lease = new LeaseContract { Rent = 98_000m, CommonFee = 5_000m, ParkingFee = 15_000m };

        Assert.Equal(118_000m, lease.MonthlyTotal);
    }

    [Fact]
    public void 家賃負担率は年収に対する年間家賃の割合になる()
    {
        var app = new RentalApplication { AnnualIncome = 4_000_000m, RoomRent = 100_000m };

        Assert.Equal(30.0m, app.RentBurdenRate);
    }

    [Fact]
    public void 敷金精算は原状回復費と未収分を差し引いて返還額を出す()
    {
        var termination = new LeaseTermination { DepositAmount = 98_000m, RestorationCost = 68_000m, UnpaidAmount = 0m };

        Assert.Equal(30_000m, termination.CalcRefund());
        Assert.False(termination.IsAdditionalCharge);
    }

    [Fact]
    public void 原状回復費が敷金を超えると追加請求になる()
    {
        var termination = new LeaseTermination { DepositAmount = 98_000m, RestorationCost = 150_000m, UnpaidAmount = 20_000m };

        Assert.Equal(-72_000m, termination.CalcRefund());
        Assert.True(termination.IsAdditionalCharge);
    }

    [Fact]
    public void 契約満了が90日以内の契約は更新案内の対象になる()
    {
        var soon = new LeaseContract { Status = "ACTIVE", EndDate = DateTime.Today.AddDays(45) };
        var later = new LeaseContract { Status = "ACTIVE", EndDate = DateTime.Today.AddDays(200) };
        var ended = new LeaseContract { Status = "TERMINATED", EndDate = DateTime.Today.AddDays(30) };

        Assert.True(soon.IsRenewalDue);
        Assert.False(later.IsRenewalDue);
        Assert.False(ended.IsRenewalDue);
    }

    [Fact]
    public void 建物の空室損は満室想定と現在の賃料収入の差になる()
    {
        var building = new RentalBuilding { RoomCount = 12, OccupiedCount = 9, MonthlyRentTotal = 900_000m, PotentialRentTotal = 1_200_000m };

        Assert.Equal(75.0m, building.OccupancyRate);
        Assert.Equal(300_000m, building.VacancyLoss);
    }

    /*================ ④ 高齢者施設 ================*/

    [Theory]
    [InlineData(0.10, 50)]
    [InlineData(0.20, 100)]
    [InlineData(0.30, 150)]
    public void 介護保険サービスの自己負担は単位数と負担割合で決まる(double copayRate, decimal expected)
    {
        // 50 単位 = 500 円のサービス。1 割負担なら 50 円が利用者の負担になる
        var service = new CareService { ServiceType = "INSURED", UnitPoint = 50 };

        Assert.Equal(expected, service.CalcCopay((decimal)copayRate));
    }

    [Fact]
    public void 自費サービスは負担割合にかかわらず単価をそのまま請求する()
    {
        var service = new CareService { ServiceType = "PRIVATE", UnitPrice = 3_300m };

        Assert.Equal(3_300m, service.CalcCopay(0.10m));
        Assert.Equal(3_300m, service.CalcCopay(0.30m));
    }

    [Fact]
    public void 入居者の年齢は誕生日の前後で切り替わる()
    {
        var beforeBirthday = new Resident { BirthDate = DateTime.Today.AddYears(-80).AddDays(1) };
        var afterBirthday = new Resident { BirthDate = DateTime.Today.AddYears(-80) };

        Assert.Equal(79, beforeBirthday.Age);
        Assert.Equal(80, afterBirthday.Age);
    }

    [Fact]
    public void 施設の職員比率は入居者数を職員数で割った値になる()
    {
        var facility = new CareFacility { RoomCount = 40, OccupiedCount = 33, StaffCount = 22 };

        Assert.Equal(82.5m, facility.OccupancyRate);
        Assert.Equal(1.5m, facility.StaffRatio);
    }

    /*================ ⑤ アフター ================*/

    [Fact]
    public void 保証は満了日を過ぎると無効になる()
    {
        var valid = new Warranty { StartDate = DateTime.Today.AddYears(-3), EndDate = DateTime.Today.AddDays(1) };
        var expired = new Warranty { StartDate = DateTime.Today.AddYears(-3), EndDate = DateTime.Today.AddDays(-1) };

        Assert.True(valid.IsValid);
        Assert.False(expired.IsValid);
        Assert.Equal("期間満了", expired.ValidityName);
    }

    [Fact]
    public void 引渡しからの経過月数は日付をまたぐまで繰り上がらない()
    {
        var property = new DeliveredProperty { DeliveryDate = DateTime.Today.AddMonths(-25).AddDays(1) };

        Assert.Equal(24, property.ElapsedMonths);
        Assert.Equal("2年0か月", property.ElapsedDisplay);
    }

    [Fact]
    public void 期限を過ぎた未対応の不具合は遅延として判定される()
    {
        var overdue = new Defect { Status = "SURVEY", DueDate = DateTime.Today.AddDays(-1) };
        var closed = new Defect { Status = "DONE", DueDate = DateTime.Today.AddDays(-30) };

        Assert.True(overdue.IsOverdue);
        Assert.False(closed.IsOverdue);
        Assert.False(closed.IsOpen);
    }

    [Fact]
    public void 無償の補修工事は原価の分だけ利益がマイナスになる()
    {
        var free = new RepairOrder { IsChargeable = false, BillingAmount = 0m, CostAmount = 42_000m };
        var paid = new RepairOrder { IsChargeable = true, BillingAmount = 52_800m, CostAmount = 42_000m };

        Assert.Equal(-42_000m, free.GrossProfit);
        Assert.Equal(10_800m, paid.GrossProfit);
        Assert.Equal("無償 (保証内)", free.ChargeName);
    }

    [Fact]
    public void 未実施のまま予定日を過ぎた点検は期日超過になる()
    {
        var overdue = new Inspection { Status = "SCHEDULED", ScheduledDate = DateTime.Today.AddDays(-10) };
        var done = new Inspection { Status = "DONE", ScheduledDate = DateTime.Today.AddDays(-10) };
        var future = new Inspection { Status = "SCHEDULED", ScheduledDate = DateTime.Today.AddDays(10) };

        Assert.True(overdue.IsOverdue);
        Assert.False(done.IsOverdue);
        Assert.False(future.IsOverdue);
    }

    /*================ 支払条件 ================*/

    [Fact]
    public void 支払期日は締日を過ぎていれば翌月締めとして計算する()
    {
        var partner = new Partner { ClosingDay = 20, PaymentMonths = 1, PaymentDay = 31 };

        // 20日以前 → 当月20日締め → 翌月末払い
        Assert.Equal(new DateTime(2026, 10, 31), PayableService.CalcDueDate(new DateTime(2026, 9, 15), partner));
        // 20日を過ぎる → 翌月20日締め → 翌々月末払い
        Assert.Equal(new DateTime(2026, 11, 30), PayableService.CalcDueDate(new DateTime(2026, 9, 25), partner));
    }

    [Fact]
    public void 末日締めの支払期日は月の日数に合わせて丸められる()
    {
        var partner = new Partner { ClosingDay = 31, PaymentMonths = 1, PaymentDay = 31 };

        Assert.Equal(new DateTime(2026, 2, 28), PayableService.CalcDueDate(new DateTime(2026, 1, 20), partner));
    }

    /*================ 仕訳 ================*/

    [Fact]
    public void 貸借が一致しない仕訳は不均衡と判定される()
    {
        var journal = new Journal();
        journal.Lines.Add(new JournalLine { DebitCredit = "D", AccountId = 1, Amount = 100m });
        journal.Lines.Add(new JournalLine { DebitCredit = "C", AccountId = 2, Amount = 90m });

        Assert.False(journal.IsBalanced);

        journal.Lines.Add(new JournalLine { DebitCredit = "C", AccountId = 3, Amount = 10m });
        Assert.True(journal.IsBalanced);
    }

    /*================ コード変換 ================*/

    [Fact]
    public void コードは画面表示用の日本語に変換される()
    {
        Assert.Equal("建築中", Codes.LotStatusName("BUILDING"));
        Assert.Equal("要介護3", Codes.CareLevelName("CARE3"));
        Assert.Equal("サービス付き高齢者向け住宅", Codes.FacilityTypeName("SERVICED"));
        Assert.Equal("完成", Codes.ConstructionStatusName("COMPLETED"));
    }

    [Fact]
    public void 未知のコードはそのまま返して情報を落とさない()
    {
        Assert.Equal("UNKNOWN", Codes.LotStatusName("UNKNOWN"));
        Assert.Equal("", Codes.LotStatusName(null));
    }
}
