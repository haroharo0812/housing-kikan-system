using HousingErp.Core.Data;
using HousingErp.Core.Services;

namespace HousingErp.Tests;

/// <summary>
/// データベースを使うテストの共通土台。
///
/// SQL Server が動いていない環境でもテスト実行そのものは失敗させたくないため、
/// 接続できない場合は Skip.If で各テストをスキップする。
/// </summary>
public sealed class DatabaseFixture
{
    public const string ConnectionString =
        @"Server=.\SQLEXPRESS;Database=HousingErpDb;Integrated Security=True;TrustServerCertificate=True;Encrypt=False;";

    public DatabaseFixture()
    {
        Db = new Database(ConnectionString);
        ConnectionError = Db.TestConnection();

        if (ConnectionError is null)
        {
            // デモデータまで入っているかどうかで、テストの前提を変える
            var count = Db.Scalar("SELECT COUNT(*) FROM dbo.m_segment");
            HasMaster = count is int c && c >= 5;
        }

        Master = new MasterService(Db);
        Auth = new AuthService(Db);
        Approval = new ApprovalService(Db, Auth);
        Invoices = new InvoiceService(Db, Master);
        Receipts = new ReceiptService(Db, Master);
        Payables = new PayableService(Db, Master);
        Housing = new HousingService(Db);
        Contracts = new SalesContractService(Db, Master, Approval, Invoices);
        Constructions = new ConstructionService(Db, Master, Approval, Payables);
        Development = new DevelopmentService(Db, Master, Approval, Invoices);
        Rental = new RentalService(Db, Master, Approval, Invoices);
        Care = new CareFacilityService(Db, Master, Approval, Invoices);
        After = new AfterService(Db, Master, Approval, Invoices);
        Dashboard = new DashboardService(Db);
        Journals = new JournalService(Db);
    }

    public Database Db { get; }
    public string? ConnectionError { get; }
    public bool HasMaster { get; }

    public MasterService Master { get; }
    public AuthService Auth { get; }
    public ApprovalService Approval { get; }
    public InvoiceService Invoices { get; }
    public ReceiptService Receipts { get; }
    public PayableService Payables { get; }
    public HousingService Housing { get; }
    public SalesContractService Contracts { get; }
    public ConstructionService Constructions { get; }
    public DevelopmentService Development { get; }
    public RentalService Rental { get; }
    public CareFacilityService Care { get; }
    public AfterService After { get; }
    public DashboardService Dashboard { get; }
    public JournalService Journals { get; }

    /// <summary>接続できない、またはマスタが未投入なら、その理由を返す。問題なければ null。</summary>
    public string? SkipReason =>
        ConnectionError is not null
            ? $"SQL Server に接続できないためスキップします ({ConnectionError})"
            : !HasMaster
                ? "データベースが未構築のためスキップします (setup-database.cmd を実行してください)"
                : null;
}

[CollectionDefinition("db")]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
}
