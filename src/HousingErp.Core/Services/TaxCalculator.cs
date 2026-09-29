using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>
/// 消費税の計算。
///
/// 適格請求書等保存方式 (インボイス制度) では、1 つの請求書につき
/// 税率ごとに 1 回だけ端数処理を行う。明細ごとに端数処理をして積み上げると
/// 税額がずれるため、ここでは税率単位でまとめてから丸める。
/// 端数は切り捨て (一般的な実務に合わせた既定値)。
/// </summary>
public static class TaxCalculator
{
    /// <summary>税率ごとの内訳。</summary>
    public sealed record TaxBreakdown(decimal TaxRate, decimal TaxableAmount, decimal TaxAmount);

    /// <summary>
    /// 明細 (金額と税区分) から、税率ごとの税額を求める。
    /// 非課税・不課税の明細は税額 0 として扱う。
    /// </summary>
    public static List<TaxBreakdown> Calculate(
        IEnumerable<(decimal Amount, TaxClass? Tax)> lines, bool roundDown = true)
    {
        var groups = lines
            .GroupBy(l => l.Tax is null || l.Tax.IsNonTaxable ? 0m : l.Tax.TaxRate)
            .OrderByDescending(g => g.Key);

        var result = new List<TaxBreakdown>();
        foreach (var g in groups)
        {
            var taxable = g.Sum(l => l.Amount);
            var raw = taxable * g.Key;
            var tax = g.Key == 0m ? 0m : Round(raw, roundDown);
            result.Add(new TaxBreakdown(g.Key, taxable, tax));
        }
        return result;
    }

    private static decimal Round(decimal value, bool roundDown) =>
        roundDown ? Math.Truncate(value) : Math.Round(value, 0, MidpointRounding.AwayFromZero);

    /// <summary>単一の税率での税額。</summary>
    public static decimal TaxOf(decimal amount, decimal taxRate, bool roundDown = true) =>
        taxRate <= 0 ? 0 : Round(amount * taxRate, roundDown);

    /// <summary>税込額から税抜額と税額を割り戻す。</summary>
    public static (decimal Net, decimal Tax) Reverse(decimal grossAmount, decimal taxRate, bool roundDown = true)
    {
        if (taxRate <= 0) return (grossAmount, 0);
        var net = Round(grossAmount / (1 + taxRate), roundDown);
        return (net, grossAmount - net);
    }

    /// <summary>請求明細に税区分マスタを突き合わせて、税額の合計を求める。</summary>
    public static decimal TotalTax(IEnumerable<InvoiceLine> lines, IReadOnlyList<TaxClass> taxClasses)
    {
        var map = taxClasses.ToDictionary(t => t.TaxClassId);
        var pairs = lines.Select(l =>
            (l.Amount, Tax: l.TaxClassId.HasValue && map.TryGetValue(l.TaxClassId.Value, out var t) ? t : null));
        return Calculate(pairs).Sum(b => b.TaxAmount);
    }
}
