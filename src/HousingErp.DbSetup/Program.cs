using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;
using HousingErp.Core.Services;

namespace HousingErp.DbSetup;

/// <summary>
/// データベースの作成とデモデータの投入。
///
///   (引数なし)  スキーマとマスタを作る
///   --demo      デモ業務データも入れ、月次請求・入金までアプリと同じ処理で作る
///   --check     接続確認だけ行う (アプリ起動前のチェックに使う)
///   --billing   当月・前月の月次請求だけを作り直す
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        var settings = AppSettings.Load();
        var master = settings.WithDatabase("master");

        try
        {
            if (args.Contains("--check")) return Check(settings);

            Console.WriteLine("=====================================================");
            Console.WriteLine(" 住宅総合販売基幹システム データベース構築");
            Console.WriteLine("=====================================================");
            Console.WriteLine($" 接続先 : {settings.DescribeConnection()}");
            Console.WriteLine();

            if (args.Contains("--billing"))
            {
                GenerateBilling(settings);
                return 0;
            }

            var scriptDir = FindScriptDirectory();
            Console.WriteLine($" スクリプト : {scriptDir}");
            Console.WriteLine();

            RunScript(master, Path.Combine(scriptDir, "01_schema.sql"));
            RunScript(master, Path.Combine(scriptDir, "02_master_seed.sql"));

            if (args.Contains("--demo"))
            {
                RunScript(master, Path.Combine(scriptDir, "03_demo_seed.sql"));
                GenerateBilling(settings);
            }

            Console.WriteLine();
            Console.WriteLine(" 完了しました。");
            Console.WriteLine(" ログインID : admin / パスワード : Password1!");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine();
            Console.Error.WriteLine($"[エラー] {ex.Message}");
            if (ex is SqlException)
            {
                Console.Error.WriteLine();
                Console.Error.WriteLine("SQL Server に接続できない場合は、次を確認してください。");
                Console.Error.WriteLine("  1. SQL Server (SQLEXPRESS) のサービスが起動しているか");
                Console.Error.WriteLine("  2. appsettings.json の connectionString が正しいか");
            }
            return 1;
        }
    }

    private static int Check(AppSettings settings)
    {
        var db = new Database(settings.ConnectionString);
        var error = db.TestConnection();
        if (error is null)
        {
            Console.WriteLine($"接続できました : {settings.DescribeConnection()}");
            return 0;
        }

        Console.Error.WriteLine($"接続できません : {settings.DescribeConnection()}");
        Console.Error.WriteLine(error);
        return 2;
    }

    /// <summary>db フォルダを探す。実行フォルダからさかのぼって最初に見つかったものを使う。</summary>
    private static string FindScriptDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "db");
            if (File.Exists(Path.Combine(candidate, "01_schema.sql"))) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException("db\\01_schema.sql が見つかりません。");
    }

    /// <summary>
    /// SQL スクリプトを GO で区切って実行する。
    /// GO は SQL Server の構文ではなくクライアント側の区切りのため、自前で分ける必要がある。
    /// </summary>
    private static void RunScript(string connectionString, string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"スクリプトがありません: {path}");

        Console.Write($" {Path.GetFileName(path)} を実行中 ... ");

        var sql = File.ReadAllText(path, Encoding.UTF8);
        var batches = Regex.Split(sql, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
                           .Where(b => !string.IsNullOrWhiteSpace(b))
                           .ToList();

        using var con = new SqlConnection(connectionString);
        con.Open();

        foreach (var batch in batches)
        {
            using var cmd = new SqlCommand(batch, con) { CommandTimeout = 600 };
            cmd.ExecuteNonQuery();
        }

        Console.WriteLine($"完了 ({batches.Count} バッチ)");
    }

    /// <summary>
    /// 月次請求と入金を、アプリと同じサービスを通して作る。
    /// 画面から実行するのと同じ処理なので、デモデータでも整合の取れた会計データになる。
    /// </summary>
    private static void GenerateBilling(AppSettings settings)
    {
        var db = new Database(settings.ConnectionString);
        var auth = new AuthService(db);
        var masterService = new MasterService(db);
        var approval = new ApprovalService(db, auth);
        var invoices = new InvoiceService(db, masterService);
        var receipts = new ReceiptService(db, masterService);
        var rental = new RentalService(db, masterService, approval, invoices);
        var care = new CareFacilityService(db, masterService, approval, invoices);
        var development = new DevelopmentService(db, masterService, approval, invoices);
        var after = new AfterService(db, masterService, approval, invoices);
        var contracts = new SalesContractService(db, masterService, approval, invoices);

        var adminId = masterService.GetUsers().FirstOrDefault(u => u.LoginId == "admin")?.UserId;

        Console.WriteLine();
        Console.WriteLine(" 月次請求を作成しています ...");

        // 前月と当月の 2 か月分
        var today = DateTime.Today;
        for (var back = 1; back >= 0; back--)
        {
            var target = today.AddMonths(-back);
            var ym = target.ToString("yyyyMM");
            var invoiceDate = new DateTime(target.Year, target.Month, 1);

            var lease = rental.CreateMonthlyBillings(ym, invoiceDate, adminId);
            var careCount = care.CreateMonthlyInvoices(ym, invoiceDate, adminId);
            var tenant = development.CreateMonthlyInvoices(ym, invoiceDate, adminId);

            Console.WriteLine($"   {ym} : 賃貸 {lease} 件 / 施設 {careCount} 件 / テナント {tenant} 件");
        }

        // 戸建の資金計画のうち、期日が来ているものを請求する
        var billed = 0;
        foreach (var contract in contracts.Search(status: "APPROVED").Concat(contracts.Search(status: "DELIVERED")))
        {
            foreach (var schedule in contracts.GetSchedules(contract.ContractId))
            {
                if (schedule.Status != "PLAN" || schedule.PlannedDate > today) continue;
                contracts.BillSchedule(schedule.ScheduleId, adminId);
                billed++;
            }
        }
        Console.WriteLine($"   戸建の資金計画 : {billed} 件を請求");

        // 有償の補修工事を請求する
        var repairBilled = 0;
        foreach (var repair in after.GetRepairs(status: "COMPLETED"))
        {
            if (!repair.IsChargeable || repair.InvoiceId.HasValue || repair.BillingAmount <= 0) continue;
            after.CompleteRepair(repair.RepairOrderId, repair.CompletedDate ?? today, repair.CostAmount, adminId);
            repairBilled++;
        }
        Console.WriteLine($"   補修工事 : {repairBilled} 件を請求");

        Console.WriteLine();
        Console.WriteLine(" 入金を消し込んでいます ...");

        // 期日を過ぎた請求のうち 8 割を入金済みにする (残りは滞納として残す)
        var arrears = invoices.GetArrears();
        var paid = 0;
        var index = 0;
        foreach (var row in arrears)
        {
            index++;
            if (index % 5 == 0) continue;   // 5 件に 1 件は未入金のまま残す

            var receipt = new Receipt
            {
                ReceiptDate = row.DueDate ?? today,
                PartnerId = row.PartnerId,
                PayerName = row.PartnerName,
                Amount = row.UnpaidAmount,
                Method = "TRANSFER",
                SegmentCode = row.SegmentCode,
                BankName = "さくら中央銀行",
            };
            receipts.Create(receipt, new[] { (row.InvoiceId, row.UnpaidAmount) }, adminId);
            paid++;
        }

        Console.WriteLine($"   {paid} 件を入金消込 (未入金 {arrears.Count - paid} 件は滞納として残す)");
    }
}
