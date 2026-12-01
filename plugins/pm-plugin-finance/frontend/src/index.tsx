import { useEffect, useState } from 'react';
import type { FrontendPluginContext } from '../../../pmapp/src/PluginSdk.Web';

function apiHeaders(json = false): Record<string, string> {
  const token = localStorage.getItem('pmapp_access_token');
  return {
    ...(json ? { 'Content-Type': 'application/json' } : {}),
    ...(token ? { Authorization: `Bearer ${token}` } : {}),
  };
}

function FinanceDashboardWidget() {
  const [summary, setSummary] = useState<{ totalCollected: number; totalOutstanding: number; netProfit: number } | null>(null);

  useEffect(() => {
    fetch('/api/v1/p/finance/summary', { headers: apiHeaders() })
      .then((r) => (r.ok ? r.json() : null))
      .then((d) => d && setSummary(d));
  }, []);

  return (
    <div className="rounded-card border border-emerald-200 bg-emerald-50/70 p-4 space-y-1">
      <div className="text-sm font-semibold text-emerald-900">Finance Overview</div>
      {summary ? (
        <div className="flex gap-6 text-xs text-emerald-800 pt-1">
          <span>Collected: <strong>{summary.totalCollected.toLocaleString()}</strong></span>
          <span>Outstanding: <strong>{summary.totalOutstanding.toLocaleString()}</strong></span>
          <span>Net Profit: <strong>{summary.netProfit.toLocaleString()}</strong></span>
        </div>
      ) : (
        <div className="text-xs text-emerald-700">Loading finance metrics...</div>
      )}
    </div>
  );
}

function FinanceProjectTab() {
  return (
    <span className="inline-flex items-center gap-1 rounded border border-dashed border-emerald-300 bg-emerald-50 px-2.5 py-0.5 text-xs font-medium text-emerald-800">
      🧩 Invoices &amp; Expenses
    </span>
  );
}

function FinanceClientTab() {
  return (
    <div className="mt-3 rounded border border-dashed border-emerald-200 bg-emerald-50/60 p-2.5 text-xs text-emerald-800">
      🧩 Client Billing &amp; Estimates (Finance Plugin)
    </div>
  );
}

function FinanceWorkspacePage() {
  const [tab, setTab] = useState<'invoices' | 'estimates' | 'expenses'>('invoices');
  const [summary, setSummary] = useState<any>(null);
  const [invoices, setInvoices] = useState<any[]>([]);
  const [estimates, setEstimates] = useState<any[]>([]);
  const [expenses, setExpenses] = useState<any[]>([]);
  const [desc, setDesc] = useState('');
  const [amount, setAmount] = useState(1000000);

  const loadAll = async () => {
    const [s, inv, est, exp] = await Promise.all([
      fetch('/api/v1/p/finance/summary', { headers: apiHeaders() }).then((r) => (r.ok ? r.json() : null)),
      fetch('/api/v1/p/finance/invoices', { headers: apiHeaders() }).then((r) => (r.ok ? r.json() : [])),
      fetch('/api/v1/p/finance/estimates', { headers: apiHeaders() }).then((r) => (r.ok ? r.json() : [])),
      fetch('/api/v1/p/finance/expenses', { headers: apiHeaders() }).then((r) => (r.ok ? r.json() : [])),
    ]);
    setSummary(s);
    setInvoices(inv);
    setEstimates(est);
    setExpenses(exp);
  };

  useEffect(() => {
    loadAll();
  }, []);

  const createQuickInvoice = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!desc.trim()) return;
    await fetch('/api/v1/p/finance/invoices', {
      method: 'POST',
      headers: apiHeaders(true),
      body: JSON.stringify({
        currency: 'IDR',
        taxRate: 11,
        items: [{ description: desc, quantity: 1, unitPrice: Number(amount) }],
      }),
    });
    setDesc('');
    await loadAll();
  };

  const payFull = async (inv: any) => {
    const remaining = inv.totalAmount - inv.paidAmount;
    if (remaining <= 0) return;
    await fetch(`/api/v1/p/finance/invoices/${inv.id}/payments`, {
      method: 'POST',
      headers: apiHeaders(true),
      body: JSON.stringify({ amount: remaining, method: 'BankTransfer' }),
    });
    await loadAll();
  };

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-bold text-slate-900">Finance, Billing &amp; Payment</h1>
        <p className="text-sm text-slate-500">Estimates, Invoices (11% Tax), Payments, and Profit/Loss.</p>
      </div>

      {summary && (
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-4">
          <div className="rounded-card border border-slate-200 bg-surface p-4">
            <div className="text-xs text-slate-500">Total Invoiced</div>
            <div className="mt-1 text-xl font-bold">{summary.totalInvoiced.toLocaleString()}</div>
          </div>
          <div className="rounded-card border border-slate-200 bg-surface p-4">
            <div className="text-xs text-slate-500">Collected</div>
            <div className="mt-1 text-xl font-bold text-emerald-700">{summary.totalCollected.toLocaleString()}</div>
          </div>
          <div className="rounded-card border border-slate-200 bg-surface p-4">
            <div className="text-xs text-slate-500">Expenses</div>
            <div className="mt-1 text-xl font-bold text-red-600">{summary.totalExpenses.toLocaleString()}</div>
          </div>
          <div className="rounded-card border border-slate-200 bg-surface p-4">
            <div className="text-xs text-slate-500">Net Profit</div>
            <div className="mt-1 text-xl font-bold text-primary">{summary.netProfit.toLocaleString()}</div>
          </div>
        </div>
      )}

      <div className="flex gap-4 border-b border-slate-200 text-sm">
        {(['invoices', 'estimates', 'expenses'] as const).map((t) => (
          <button
            key={t}
            type="button"
            onClick={() => setTab(t)}
            className={`pb-2 font-medium capitalize ${tab === t ? 'border-b-2 border-primary text-primary' : 'text-slate-500'}`}
          >
            {t}
          </button>
        ))}
      </div>

      {tab === 'invoices' && (
        <div className="space-y-4">
          <form onSubmit={createQuickInvoice} className="flex flex-wrap gap-2">
            <input
              placeholder="Item description..."
              value={desc}
              onChange={(e) => setDesc(e.target.value)}
              className="flex-1 min-w-[200px] rounded-control border border-slate-200 px-3 py-2 text-sm"
            />
            <input
              type="number"
              value={amount}
              onChange={(e) => setAmount(Number(e.target.value))}
              className="w-40 rounded-control border border-slate-200 px-3 py-2 text-sm"
            />
            <button type="submit" className="rounded-control bg-primary px-4 py-2 text-sm font-medium text-white">
              Create Invoice (+11% Tax)
            </button>
          </form>

          <div className="rounded-card border border-slate-200 bg-surface overflow-hidden">
            <table className="w-full text-left text-sm">
              <thead className="border-b border-slate-200 bg-slate-50 text-xs uppercase text-slate-500">
                <tr>
                  <th className="px-4 py-3">Invoice</th>
                  <th className="px-4 py-3">Total</th>
                  <th className="px-4 py-3">Paid</th>
                  <th className="px-4 py-3">Status</th>
                  <th className="px-4 py-3 text-right">Action</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {invoices.map((inv) => (
                  <tr key={inv.id}>
                    <td className="px-4 py-3 font-mono text-xs font-semibold">{inv.invoiceNumber}</td>
                    <td className="px-4 py-3">{inv.currency} {inv.totalAmount.toLocaleString()}</td>
                    <td className="px-4 py-3">{inv.currency} {inv.paidAmount.toLocaleString()}</td>
                    <td className="px-4 py-3"><span className="rounded bg-slate-100 px-2 py-0.5 text-xs">{inv.status}</span></td>
                    <td className="px-4 py-3 text-right">
                      {inv.status !== 'Paid' && (
                        <button
                          type="button"
                          onClick={() => payFull(inv)}
                          className="rounded bg-emerald-600 px-2.5 py-1 text-xs font-medium text-white"
                        >
                          Record Payment
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'estimates' && (
        <div className="rounded-card border border-slate-200 bg-surface p-4 text-sm text-slate-600">
          Total Estimates: {estimates.length}
        </div>
      )}

      {tab === 'expenses' && (
        <div className="rounded-card border border-slate-200 bg-surface p-4 text-sm text-slate-600">
          Total Expenses recorded: {expenses.length}
        </div>
      )}
    </div>
  );
}

export function register(ctx: FrontendPluginContext) {
  ctx.registerAddOnMenuItem({
    id: 'finance-menu',
    pluginId: 'finance',
    label: 'Finance',
    path: '/p/finance',
    order: 1,
  });

  ctx.registerRoute({
    pluginId: 'finance',
    path: '/p/finance',
    component: FinanceWorkspacePage,
  });

  ctx.registerSlotComponent({
    pluginId: 'finance',
    slotName: 'dashboard.widgets',
    id: 'finance-widget',
    component: FinanceDashboardWidget,
    order: 1,
  });

  ctx.registerSlotComponent({
    pluginId: 'finance',
    slotName: 'project.details.tabs',
    id: 'finance-project-tab',
    component: FinanceProjectTab,
    order: 1,
  });

  ctx.registerSlotComponent({
    pluginId: 'finance',
    slotName: 'client.details.tabs',
    id: 'finance-client-tab',
    component: FinanceClientTab,
    order: 1,
  });
}
