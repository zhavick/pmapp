using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PMApp.Plugin.Abstractions;

namespace FinancePlugin;

public sealed class FinancePluginEntry : IPlugin, IPluginDbMigration, IPluginPermissionProvider
{
    public PluginManifest Manifest => new(
        PluginId: "finance",
        Name: "Finance, Billing & Payment",
        Version: "1.0.0",
        Description: "Estimates, Invoices, Taxes, Multi-currency Payments & Expenses tracking.",
        RequiresCore: ">=1.0.0 <2.0.0",
        DefaultPrice: 199m);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration) { }

    public IReadOnlyList<PluginPermissionDefinition> GetPermissions() =>
    [
        new("finance.estimates.manage", "Manage Estimates", "Finance"),
        new("finance.invoices.manage", "Manage Invoices & Taxes", "Finance"),
        new("finance.payments.record", "Record Payments", "Finance"),
        new("finance.expenses.manage", "Manage Expenses & Profit/Loss", "Finance")
    ];

    public async Task ApplyMigrationsAsync(NpgsqlConnection adminConnection, CancellationToken ct = default)
    {
        const string sql = """
            CREATE TABLE IF NOT EXISTS plugin_finance_taxes (
                id uuid PRIMARY KEY,
                tenant_id uuid NOT NULL,
                name varchar(100) NOT NULL,
                rate_percent numeric(6,2) NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS plugin_finance_estimates (
                id uuid PRIMARY KEY,
                tenant_id uuid NOT NULL,
                client_id uuid NULL,
                project_id uuid NULL,
                estimate_number varchar(50) NOT NULL,
                status varchar(32) NOT NULL DEFAULT 'Draft',
                tax_rate numeric(6,2) NOT NULL DEFAULT 0,
                subtotal numeric(18,2) NOT NULL DEFAULT 0,
                total numeric(18,2) NOT NULL DEFAULT 0,
                valid_until date NULL,
                created_at timestamptz NOT NULL DEFAULT now()
            );

            CREATE TABLE IF NOT EXISTS plugin_finance_estimate_items (
                id uuid PRIMARY KEY,
                tenant_id uuid NOT NULL,
                estimate_id uuid NOT NULL REFERENCES plugin_finance_estimates(id) ON DELETE CASCADE,
                description varchar(250) NOT NULL,
                quantity numeric(12,2) NOT NULL DEFAULT 1,
                unit_price numeric(18,2) NOT NULL DEFAULT 0,
                total numeric(18,2) NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS plugin_finance_invoices (
                id uuid PRIMARY KEY,
                tenant_id uuid NOT NULL,
                client_id uuid NULL,
                project_id uuid NULL,
                estimate_id uuid NULL,
                invoice_number varchar(50) NOT NULL,
                status varchar(32) NOT NULL DEFAULT 'Draft',
                currency varchar(10) NOT NULL DEFAULT 'IDR',
                tax_rate numeric(6,2) NOT NULL DEFAULT 0,
                discount_type varchar(20) NOT NULL DEFAULT 'None',
                discount_value numeric(18,2) NOT NULL DEFAULT 0,
                subtotal numeric(18,2) NOT NULL DEFAULT 0,
                total_amount numeric(18,2) NOT NULL DEFAULT 0,
                paid_amount numeric(18,2) NOT NULL DEFAULT 0,
                due_date date NULL,
                created_at timestamptz NOT NULL DEFAULT now()
            );

            CREATE TABLE IF NOT EXISTS plugin_finance_invoice_items (
                id uuid PRIMARY KEY,
                tenant_id uuid NOT NULL,
                invoice_id uuid NOT NULL REFERENCES plugin_finance_invoices(id) ON DELETE CASCADE,
                description varchar(250) NOT NULL,
                quantity numeric(12,2) NOT NULL DEFAULT 1,
                unit_price numeric(18,2) NOT NULL DEFAULT 0,
                total numeric(18,2) NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS plugin_finance_payments (
                id uuid PRIMARY KEY,
                tenant_id uuid NOT NULL,
                invoice_id uuid NOT NULL REFERENCES plugin_finance_invoices(id) ON DELETE CASCADE,
                amount numeric(18,2) NOT NULL,
                method varchar(50) NOT NULL DEFAULT 'BankTransfer',
                reference_no varchar(100) NULL,
                paid_at timestamptz NOT NULL DEFAULT now()
            );

            CREATE TABLE IF NOT EXISTS plugin_finance_expenses (
                id uuid PRIMARY KEY,
                tenant_id uuid NOT NULL,
                project_id uuid NULL,
                category varchar(100) NOT NULL,
                title varchar(250) NOT NULL,
                amount numeric(18,2) NOT NULL,
                expense_date date NOT NULL DEFAULT current_date,
                created_at timestamptz NOT NULL DEFAULT now()
            );

            GRANT SELECT, INSERT, UPDATE, DELETE ON
                plugin_finance_taxes,
                plugin_finance_estimates,
                plugin_finance_estimate_items,
                plugin_finance_invoices,
                plugin_finance_invoice_items,
                plugin_finance_payments,
                plugin_finance_expenses
            TO pmapp_app;

            DO $$
            DECLARE t text;
            BEGIN
                FOREACH t IN ARRAY ARRAY[
                    'plugin_finance_taxes',
                    'plugin_finance_estimates',
                    'plugin_finance_estimate_items',
                    'plugin_finance_invoices',
                    'plugin_finance_invoice_items',
                    'plugin_finance_payments',
                    'plugin_finance_expenses'
                ]
                LOOP
                    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
                    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
                    EXECUTE format('DROP POLICY IF EXISTS tenant_isolation ON %I', t);
                    EXECUTE format(
                        'CREATE POLICY tenant_isolation ON %I USING (tenant_id = NULLIF(current_setting(''app.current_tenant_id'', true), '''')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting(''app.current_tenant_id'', true), '''')::uuid)',
                        t
                    );
                END LOOP;
            END $$;
            """;

        await using var cmd = new NpgsqlCommand(sql, adminConnection);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public void MapEndpoints(IEndpointRouteBuilder pluginGroup)
    {
        static async Task<NpgsqlConnection> OpenTenantConnAsync(ITenantContext tenant, IConfiguration cfg)
        {
            var connStr = cfg.GetConnectionString("Default")
                ?? "Host=localhost;Port=5432;Database=pmapp_dev;Username=pmapp_app;Password=pmapp_app_password";
            var conn = new NpgsqlConnection(connStr);
            await conn.OpenAsync();
            await using var setCmd = new NpgsqlCommand("SELECT set_config('app.current_tenant_id', @tid, false)", conn);
            setCmd.Parameters.AddWithValue("tid", tenant.CurrentTenantId.ToString());
            await setCmd.ExecuteNonQueryAsync();
            return conn;
        }

        // Taxes
        pluginGroup.MapGet("/taxes", async (ITenantContext tenant, IConfiguration cfg) =>
        {
            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            await using var cmd = new NpgsqlCommand("SELECT id, name, rate_percent FROM plugin_finance_taxes ORDER BY name", conn);
            await using var r = await cmd.ExecuteReaderAsync();
            var list = new List<object>();
            while (await r.ReadAsync()) list.Add(new { id = r.GetGuid(0), name = r.GetString(1), ratePercent = r.GetDecimal(2) });
            return Results.Ok(list);
        });

        pluginGroup.MapPost("/taxes", async (TaxReq req, ITenantContext tenant, IConfiguration cfg) =>
        {
            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            var id = Guid.NewGuid();
            await using var cmd = new NpgsqlCommand("INSERT INTO plugin_finance_taxes (id, tenant_id, name, rate_percent) VALUES (@id, @tid, @n, @r)", conn);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("tid", tenant.CurrentTenantId);
            cmd.Parameters.AddWithValue("n", req.Name.Trim());
            cmd.Parameters.AddWithValue("r", req.RatePercent);
            await cmd.ExecuteNonQueryAsync();
            return Results.Created($"/api/v1/p/finance/taxes/{id}", new { id, name = req.Name, ratePercent = req.RatePercent });
        });

        // Estimates
        pluginGroup.MapGet("/estimates", async (ITenantContext tenant, IConfiguration cfg) =>
        {
            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            await using var cmd = new NpgsqlCommand("SELECT id, estimate_number, client_id, project_id, status, tax_rate, subtotal, total, created_at FROM plugin_finance_estimates ORDER BY created_at DESC", conn);
            await using var r = await cmd.ExecuteReaderAsync();
            var list = new List<object>();
            while (await r.ReadAsync())
            {
                list.Add(new
                {
                    id = r.GetGuid(0),
                    estimateNumber = r.GetString(1),
                    clientId = r.IsDBNull(2) ? (Guid?)null : r.GetGuid(2),
                    projectId = r.IsDBNull(3) ? (Guid?)null : r.GetGuid(3),
                    status = r.GetString(4),
                    taxRate = r.GetDecimal(5),
                    subtotal = r.GetDecimal(6),
                    total = r.GetDecimal(7),
                    createdAt = r.GetDateTime(8)
                });
            }
            return Results.Ok(list);
        });

        pluginGroup.MapPost("/estimates", async (EstimateReq req, ITenantContext tenant, IConfiguration cfg) =>
        {
            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            await using var tx = await conn.BeginTransactionAsync();

            var id = Guid.NewGuid();
            var number = $"EST-{DateTime.UtcNow:yyyyMM}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
            var subtotal = req.Items.Sum(i => i.Quantity * i.UnitPrice);
            var total = Math.Round(subtotal * (1 + req.TaxRate / 100m), 2);

            await using (var cmd = new NpgsqlCommand(
                "INSERT INTO plugin_finance_estimates (id, tenant_id, client_id, project_id, estimate_number, status, tax_rate, subtotal, total) VALUES (@id, @tid, @cid, @pid, @num, 'Draft', @tax, @sub, @tot)",
                conn, tx))
            {
                cmd.Parameters.AddWithValue("id", id);
                cmd.Parameters.AddWithValue("tid", tenant.CurrentTenantId);
                cmd.Parameters.AddWithValue("cid", (object?)req.ClientId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("pid", (object?)req.ProjectId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("num", number);
                cmd.Parameters.AddWithValue("tax", req.TaxRate);
                cmd.Parameters.AddWithValue("sub", subtotal);
                cmd.Parameters.AddWithValue("tot", total);
                await cmd.ExecuteNonQueryAsync();
            }

            foreach (var item in req.Items)
            {
                await using var icmd = new NpgsqlCommand(
                    "INSERT INTO plugin_finance_estimate_items (id, tenant_id, estimate_id, description, quantity, unit_price, total) VALUES (@id, @tid, @eid, @d, @q, @u, @t)",
                    conn, tx);
                icmd.Parameters.AddWithValue("id", Guid.NewGuid());
                icmd.Parameters.AddWithValue("tid", tenant.CurrentTenantId);
                icmd.Parameters.AddWithValue("eid", id);
                icmd.Parameters.AddWithValue("d", item.Description);
                icmd.Parameters.AddWithValue("q", item.Quantity);
                icmd.Parameters.AddWithValue("u", item.UnitPrice);
                icmd.Parameters.AddWithValue("t", item.Quantity * item.UnitPrice);
                await icmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return Results.Created($"/api/v1/p/finance/estimates/{id}", new { id, estimateNumber = number, status = "Draft", subtotal, total });
        });

        pluginGroup.MapPatch("/estimates/{id:guid}/status", async (Guid id, StatusReq req, ITenantContext tenant, IConfiguration cfg) =>
        {
            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            await using var cmd = new NpgsqlCommand("UPDATE plugin_finance_estimates SET status = @s WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("s", req.Status);
            cmd.Parameters.AddWithValue("id", id);
            var rows = await cmd.ExecuteNonQueryAsync();
            return rows == 0 ? Results.NotFound() : Results.Ok(new { id, status = req.Status });
        });

        pluginGroup.MapPost("/estimates/{id:guid}/convert-to-invoice", async (Guid id, ITenantContext tenant, IConfiguration cfg) =>
        {
            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            await using var tx = await conn.BeginTransactionAsync();

            Guid? clientId = null, projectId = null;
            decimal taxRate = 0, subtotal = 0, total = 0;

            await using (var q = new NpgsqlCommand("SELECT client_id, project_id, tax_rate, subtotal, total FROM plugin_finance_estimates WHERE id = @id", conn, tx))
            {
                q.Parameters.AddWithValue("id", id);
                await using var r = await q.ExecuteReaderAsync();
                if (!await r.ReadAsync()) return Results.NotFound();
                clientId = r.IsDBNull(0) ? null : r.GetGuid(0);
                projectId = r.IsDBNull(1) ? null : r.GetGuid(1);
                taxRate = r.GetDecimal(2);
                subtotal = r.GetDecimal(3);
                total = r.GetDecimal(4);
            }

            var invId = Guid.NewGuid();
            var invNo = $"INV-{DateTime.UtcNow:yyyyMM}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";

            await using (var ins = new NpgsqlCommand(
                "INSERT INTO plugin_finance_invoices (id, tenant_id, client_id, project_id, estimate_id, invoice_number, status, currency, tax_rate, subtotal, total_amount, paid_amount) VALUES (@id, @tid, @cid, @pid, @eid, @num, 'Draft', 'IDR', @tax, @sub, @tot, 0)",
                conn, tx))
            {
                ins.Parameters.AddWithValue("id", invId);
                ins.Parameters.AddWithValue("tid", tenant.CurrentTenantId);
                ins.Parameters.AddWithValue("cid", (object?)clientId ?? DBNull.Value);
                ins.Parameters.AddWithValue("pid", (object?)projectId ?? DBNull.Value);
                ins.Parameters.AddWithValue("eid", id);
                ins.Parameters.AddWithValue("num", invNo);
                ins.Parameters.AddWithValue("tax", taxRate);
                ins.Parameters.AddWithValue("sub", subtotal);
                ins.Parameters.AddWithValue("tot", total);
                await ins.ExecuteNonQueryAsync();
            }

            await using (var copyItems = new NpgsqlCommand(
                "INSERT INTO plugin_finance_invoice_items (id, tenant_id, invoice_id, description, quantity, unit_price, total) SELECT gen_random_uuid(), tenant_id, @invId, description, quantity, unit_price, total FROM plugin_finance_estimate_items WHERE estimate_id = @eid",
                conn, tx))
            {
                copyItems.Parameters.AddWithValue("invId", invId);
                copyItems.Parameters.AddWithValue("eid", id);
                await copyItems.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return Results.Created($"/api/v1/p/finance/invoices/{invId}", new { id = invId, invoiceNumber = invNo, status = "Draft", totalAmount = total });
        });

        // Invoices & Payments
        pluginGroup.MapGet("/invoices", async (Guid? projectId, Guid? clientId, ITenantContext tenant, IConfiguration cfg) =>
        {
            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            var sql = "SELECT id, invoice_number, client_id, project_id, status, currency, tax_rate, subtotal, total_amount, paid_amount, due_date, created_at FROM plugin_finance_invoices WHERE 1=1";
            if (projectId.HasValue) sql += " AND project_id = @pid";
            if (clientId.HasValue) sql += " AND client_id = @cid";
            sql += " ORDER BY created_at DESC";

            await using var cmd = new NpgsqlCommand(sql, conn);
            if (projectId.HasValue) cmd.Parameters.AddWithValue("pid", projectId.Value);
            if (clientId.HasValue) cmd.Parameters.AddWithValue("cid", clientId.Value);

            await using var r = await cmd.ExecuteReaderAsync();
            var list = new List<object>();
            while (await r.ReadAsync())
            {
                list.Add(new
                {
                    id = r.GetGuid(0),
                    invoiceNumber = r.GetString(1),
                    clientId = r.IsDBNull(2) ? (Guid?)null : r.GetGuid(2),
                    projectId = r.IsDBNull(3) ? (Guid?)null : r.GetGuid(3),
                    status = r.GetString(4),
                    currency = r.GetString(5),
                    taxRate = r.GetDecimal(6),
                    subtotal = r.GetDecimal(7),
                    totalAmount = r.GetDecimal(8),
                    paidAmount = r.GetDecimal(9),
                    dueDate = r.IsDBNull(10) ? (DateOnly?)null : DateOnly.FromDateTime(r.GetDateTime(10)),
                    createdAt = r.GetDateTime(11)
                });
            }
            return Results.Ok(list);
        });

        pluginGroup.MapPost("/invoices", async (InvoiceReq req, ITenantContext tenant, IConfiguration cfg) =>
        {
            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            await using var tx = await conn.BeginTransactionAsync();

            var id = Guid.NewGuid();
            var invNo = $"INV-{DateTime.UtcNow:yyyyMM}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
            var subtotal = req.Items.Sum(i => i.Quantity * i.UnitPrice);
            var discount = req.DiscountType == "Percent"
                ? Math.Round(subtotal * (req.DiscountValue / 100m), 2)
                : req.DiscountType == "Fixed" ? req.DiscountValue : 0m;
            var afterDiscount = Math.Max(0, subtotal - discount);
            var total = Math.Round(afterDiscount * (1 + req.TaxRate / 100m), 2);

            await using (var cmd = new NpgsqlCommand(
                "INSERT INTO plugin_finance_invoices (id, tenant_id, client_id, project_id, invoice_number, status, currency, tax_rate, discount_type, discount_value, subtotal, total_amount, paid_amount) VALUES (@id, @tid, @cid, @pid, @num, 'Draft', @cur, @tax, @dt, @dv, @sub, @tot, 0)",
                conn, tx))
            {
                cmd.Parameters.AddWithValue("id", id);
                cmd.Parameters.AddWithValue("tid", tenant.CurrentTenantId);
                cmd.Parameters.AddWithValue("cid", (object?)req.ClientId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("pid", (object?)req.ProjectId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("num", invNo);
                cmd.Parameters.AddWithValue("cur", string.IsNullOrWhiteSpace(req.Currency) ? "IDR" : req.Currency);
                cmd.Parameters.AddWithValue("tax", req.TaxRate);
                cmd.Parameters.AddWithValue("dt", req.DiscountType ?? "None");
                cmd.Parameters.AddWithValue("dv", req.DiscountValue);
                cmd.Parameters.AddWithValue("sub", subtotal);
                cmd.Parameters.AddWithValue("tot", total);
                await cmd.ExecuteNonQueryAsync();
            }

            foreach (var item in req.Items)
            {
                await using var icmd = new NpgsqlCommand(
                    "INSERT INTO plugin_finance_invoice_items (id, tenant_id, invoice_id, description, quantity, unit_price, total) VALUES (@id, @tid, @iid, @d, @q, @u, @t)",
                    conn, tx);
                icmd.Parameters.AddWithValue("id", Guid.NewGuid());
                icmd.Parameters.AddWithValue("tid", tenant.CurrentTenantId);
                icmd.Parameters.AddWithValue("iid", id);
                icmd.Parameters.AddWithValue("d", item.Description);
                icmd.Parameters.AddWithValue("q", item.Quantity);
                icmd.Parameters.AddWithValue("u", item.UnitPrice);
                icmd.Parameters.AddWithValue("t", item.Quantity * item.UnitPrice);
                await icmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return Results.Created($"/api/v1/p/finance/invoices/{id}", new { id, invoiceNumber = invNo, status = "Draft", subtotal, totalAmount = total });
        });

        pluginGroup.MapPost("/invoices/{id:guid}/payments", async (Guid id, PaymentReq req, ITenantContext tenant, IConfiguration cfg) =>
        {
            if (req.Amount <= 0) return Results.BadRequest();

            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            await using var tx = await conn.BeginTransactionAsync();

            decimal totalAmount = 0, currentPaid = 0;
            await using (var q = new NpgsqlCommand("SELECT total_amount, paid_amount FROM plugin_finance_invoices WHERE id = @id", conn, tx))
            {
                q.Parameters.AddWithValue("id", id);
                await using var r = await q.ExecuteReaderAsync();
                if (!await r.ReadAsync()) return Results.NotFound();
                totalAmount = r.GetDecimal(0);
                currentPaid = r.GetDecimal(1);
            }

            var payId = Guid.NewGuid();
            await using (var pcmd = new NpgsqlCommand(
                "INSERT INTO plugin_finance_payments (id, tenant_id, invoice_id, amount, method, reference_no) VALUES (@id, @tid, @iid, @amt, @m, @ref)",
                conn, tx))
            {
                pcmd.Parameters.AddWithValue("id", payId);
                pcmd.Parameters.AddWithValue("tid", tenant.CurrentTenantId);
                pcmd.Parameters.AddWithValue("iid", id);
                pcmd.Parameters.AddWithValue("amt", req.Amount);
                pcmd.Parameters.AddWithValue("m", string.IsNullOrWhiteSpace(req.Method) ? "BankTransfer" : req.Method);
                pcmd.Parameters.AddWithValue("ref", (object?)req.ReferenceNo ?? DBNull.Value);
                await pcmd.ExecuteNonQueryAsync();
            }

            var newPaid = currentPaid + req.Amount;
            var newStatus = newPaid >= totalAmount ? "Paid" : "PartiallyPaid";

            await using (var ucmd = new NpgsqlCommand("UPDATE plugin_finance_invoices SET paid_amount = @paid, status = @st WHERE id = @id", conn, tx))
            {
                ucmd.Parameters.AddWithValue("paid", newPaid);
                ucmd.Parameters.AddWithValue("st", newStatus);
                ucmd.Parameters.AddWithValue("id", id);
                await ucmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return Results.Ok(new { paymentId = payId, invoiceId = id, paidAmount = newPaid, status = newStatus });
        });

        // Expenses & Profit/Loss Summary
        pluginGroup.MapGet("/expenses", async (ITenantContext tenant, IConfiguration cfg) =>
        {
            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            await using var cmd = new NpgsqlCommand("SELECT id, project_id, category, title, amount, expense_date FROM plugin_finance_expenses ORDER BY expense_date DESC", conn);
            await using var r = await cmd.ExecuteReaderAsync();
            var list = new List<object>();
            while (await r.ReadAsync())
            {
                list.Add(new
                {
                    id = r.GetGuid(0),
                    projectId = r.IsDBNull(1) ? (Guid?)null : r.GetGuid(1),
                    category = r.GetString(2),
                    title = r.GetString(3),
                    amount = r.GetDecimal(4),
                    expenseDate = DateOnly.FromDateTime(r.GetDateTime(5))
                });
            }
            return Results.Ok(list);
        });

        pluginGroup.MapPost("/expenses", async (ExpenseReq req, ITenantContext tenant, IConfiguration cfg) =>
        {
            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            var id = Guid.NewGuid();
            await using var cmd = new NpgsqlCommand(
                "INSERT INTO plugin_finance_expenses (id, tenant_id, project_id, category, title, amount) VALUES (@id, @tid, @pid, @cat, @title, @amt)", conn);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("tid", tenant.CurrentTenantId);
            cmd.Parameters.AddWithValue("pid", (object?)req.ProjectId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("cat", string.IsNullOrWhiteSpace(req.Category) ? "Operational" : req.Category);
            cmd.Parameters.AddWithValue("title", req.Title.Trim());
            cmd.Parameters.AddWithValue("amt", req.Amount);
            await cmd.ExecuteNonQueryAsync();
            return Results.Created($"/api/v1/p/finance/expenses/{id}", new { id, req.Title, req.Amount });
        });

        pluginGroup.MapGet("/summary", async (ITenantContext tenant, IConfiguration cfg) =>
        {
            await using var conn = await OpenTenantConnAsync(tenant, cfg);
            decimal totalInvoiced = 0, totalCollected = 0, totalExpenses = 0;

            await using (var cmd = new NpgsqlCommand("SELECT COALESCE(SUM(total_amount),0), COALESCE(SUM(paid_amount),0) FROM plugin_finance_invoices WHERE status <> 'Cancelled'", conn))
            await using (var r = await cmd.ExecuteReaderAsync())
            {
                if (await r.ReadAsync()) { totalInvoiced = r.GetDecimal(0); totalCollected = r.GetDecimal(1); }
            }

            await using (var cmd = new NpgsqlCommand("SELECT COALESCE(SUM(amount),0) FROM plugin_finance_expenses", conn))
            {
                totalExpenses = (decimal)(await cmd.ExecuteScalarAsync() ?? 0m);
            }

            return Results.Ok(new
            {
                totalInvoiced,
                totalCollected,
                totalOutstanding = totalInvoiced - totalCollected,
                totalExpenses,
                netProfit = totalCollected - totalExpenses
            });
        });
    }

    public sealed record TaxReq(string Name, decimal RatePercent);
    public sealed record LineItemReq(string Description, decimal Quantity, decimal UnitPrice);
    public sealed record EstimateReq(Guid? ClientId, Guid? ProjectId, decimal TaxRate, List<LineItemReq> Items);
    public sealed record InvoiceReq(Guid? ClientId, Guid? ProjectId, string? Currency, decimal TaxRate, string? DiscountType, decimal DiscountValue, List<LineItemReq> Items);
    public sealed record StatusReq(string Status);
    public sealed record PaymentReq(decimal Amount, string? Method, string? ReferenceNo);
    public sealed record ExpenseReq(Guid? ProjectId, string? Category, string Title, decimal Amount);
}
