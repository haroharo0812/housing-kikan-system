using HousingErp.Core.Models;
using HousingErp.Core.Services;

namespace HousingErp.Tests;

/// <summary>マスタ・ログイン・権限・採番のテスト。</summary>
[Collection("db")]
public class MasterAndAuthTests
{
    private readonly DatabaseFixture _fx;

    public MasterAndAuthTests(DatabaseFixture fx) => _fx = fx;

    [SkippableFact]
    public void 事業セグメントは5事業が登録されている()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var segments = _fx.Master.GetSegments();

        Assert.Equal(5, segments.Count);
        Assert.Equal(new[] { "01", "02", "03", "04", "05" }, segments.Select(s => s.SegmentCode));
        Assert.Contains(segments, s => s.SegmentName == "アフター定期メンテナンス事業");
    }

    [SkippableFact]
    public void 初期ユーザーでログインできる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var auth = new AuthService(_fx.Db);
        var (ok, error) = auth.Login("admin", "Password1!");

        Assert.True(ok, error);
        Assert.NotNull(auth.CurrentUser);
        Assert.Equal("ADMIN", auth.CurrentUser!.RoleCode);
    }

    [SkippableFact]
    public void パスワードが違うとログインできない()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var auth = new AuthService(_fx.Db);
        var (ok, error) = auth.Login("admin", "wrong-password");

        Assert.False(ok);
        Assert.Equal("ログインIDまたはパスワードが違います。", error);
        Assert.Null(auth.CurrentUser);
    }

    [SkippableFact]
    public void 存在しないログインIDでもパスワード違いと同じ文言を返す()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var auth = new AuthService(_fx.Db);
        var (ok, error) = auth.Login("no-such-user", "Password1!");

        Assert.False(ok);
        Assert.Equal("ログインIDまたはパスワードが違います。", error);
    }

    [SkippableFact]
    public void 管理者はすべての機能を編集できる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var auth = new AuthService(_fx.Db);
        auth.Login("admin", "Password1!");

        Assert.True(auth.CanView("DASHBOARD"));
        Assert.True(auth.CanEdit("M_USER"));
        Assert.True(auth.CanEdit("INSPECTION"));
        Assert.True(auth.VisibleFeatures.Count >= 40);
    }

    [SkippableFact]
    public void 一般利用者は利用者マスタと仕訳を編集できない()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var auth = new AuthService(_fx.Db);
        var (ok, _) = auth.Login("kodate", "Password1!");
        Assert.True(ok);

        Assert.True(auth.CanView("M_USER"));
        Assert.False(auth.CanEdit("M_USER"));
        Assert.False(auth.CanEdit("JOURNAL"));
        Assert.True(auth.CanEdit("LEAD"));
    }

    [SkippableFact]
    public void 決裁限度額を超える金額は管理職でも承認できない()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var auth = new AuthService(_fx.Db);
        auth.Login("kaigo", "Password1!");   // 決裁限度額 1,000万円

        Assert.True(auth.CanApprove(5_000_000m));
        Assert.False(auth.CanApprove(50_000_000m));

        var admin = new AuthService(_fx.Db);
        admin.Login("admin", "Password1!");
        Assert.True(admin.CanApprove(10_000_000_000m));
    }

    [SkippableFact]
    public void 勘定科目と税区分が登録されている()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var accounts = _fx.Master.GetAccounts();
        var taxes = _fx.Master.GetTaxClasses();

        Assert.Contains(accounts, a => a.AccountCode == "1130" && a.AccountName == "売掛金");
        Assert.Contains(accounts, a => a.AccountCode == "4170" && a.AccountName == "介護サービス収入");
        Assert.Contains(taxes, t => t.TaxClassCode == "T10" && t.TaxRate == 0.10m);
        Assert.Contains(taxes, t => t.TaxClassCode == "TFREE" && t.IsNonTaxable);
    }

    [SkippableFact]
    public void 取引先コードは種別ごとに連番で採番される()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var code = _fx.Master.NextPartnerCode("CUSTOMER");

        Assert.StartsWith("C", code);
        Assert.Equal(5, code.Length);
        Assert.Null(_fx.Master.GetPartnerByCode(code));   // まだ使われていない
    }

    [SkippableFact]
    public void 取引先を登録して読み直せる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var partner = new Partner
        {
            PartnerName = $"テスト取引先 {Guid.NewGuid():N}"[..20],
            PartnerType = "SUPPLIER",
            Tel = "03-0000-0000",
            ClosingDay = 20,
            PaymentMonths = 1,
            PaymentDay = 25,
        };

        var id = _fx.Master.SavePartner(partner);
        var saved = _fx.Master.GetPartner(id);

        Assert.NotNull(saved);
        Assert.Equal(partner.PartnerName, saved!.PartnerName);
        Assert.Equal("仕入先", saved.PartnerTypeName);
        Assert.Equal(20, saved.ClosingDay);

        // 後片付け : 無効にしておく (他のテストの件数に影響させない)
        saved.IsActive = false;
        _fx.Master.SavePartner(saved);
    }

    [SkippableFact]
    public void 伝票番号は同じ接頭辞で重複しない()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var generator = new NumberGenerator(_fx.Db);
        var numbers = Enumerable.Range(0, 20).Select(_ => generator.Next("TEST")).ToList();

        Assert.Equal(20, numbers.Distinct().Count());
        Assert.All(numbers, n => Assert.StartsWith($"TEST-{DateTime.Today.Year}-", n));
    }

    [SkippableFact]
    public void 商品マスタには5事業それぞれの品目がある()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        foreach (var segment in new[] { "01", "02", "03", "04", "05" })
        {
            Assert.NotEmpty(_fx.Master.GetItems(segmentCode: segment));
        }
    }

    [SkippableFact]
    public void 保証種別には品確法の10年保証が含まれる()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var types = _fx.Master.GetWarrantyTypes();
        var statutory = types.Where(t => t.IsStatutory).ToList();

        Assert.Equal(2, statutory.Count);
        Assert.All(statutory, t => Assert.Equal(120, t.WarrantyMonths));
        Assert.All(statutory, t => Assert.Equal("10年", t.PeriodDisplay));
    }

    [SkippableFact]
    public void 定期点検の計画は3か月から10年まで用意されている()
    {
        Skip.If(_fx.SkipReason is not null, _fx.SkipReason);

        var plans = _fx.Master.GetInspectionPlans();

        Assert.Equal(new[] { 3, 6, 12, 24, 60, 120 }, plans.Select(p => p.ElapsedMonths));
        Assert.Single(plans, p => !p.IsFree);   // 10年点検のみ有償
    }
}
