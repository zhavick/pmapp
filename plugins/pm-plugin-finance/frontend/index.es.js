import { jsxs as a, jsx as e } from "react/jsx-runtime";
import { useState as i, useEffect as x } from "react";
function d(n = !1) {
  const l = localStorage.getItem("pmapp_access_token");
  return {
    ...n ? { "Content-Type": "application/json" } : {},
    ...l ? { Authorization: `Bearer ${l}` } : {}
  };
}
function T() {
  const [n, l] = i(null);
  return x(() => {
    fetch("/api/v1/p/finance/summary", { headers: d() }).then((s) => s.ok ? s.json() : null).then((s) => s && l(s));
  }, []), /* @__PURE__ */ a("div", { className: "rounded-card border border-emerald-200 bg-emerald-50/70 p-4 space-y-1", children: [
    /* @__PURE__ */ e("div", { className: "text-sm font-semibold text-emerald-900", children: "Finance Overview" }),
    n ? /* @__PURE__ */ a("div", { className: "flex gap-6 text-xs text-emerald-800 pt-1", children: [
      /* @__PURE__ */ a("span", { children: [
        "Collected: ",
        /* @__PURE__ */ e("strong", { children: n.totalCollected.toLocaleString() })
      ] }),
      /* @__PURE__ */ a("span", { children: [
        "Outstanding: ",
        /* @__PURE__ */ e("strong", { children: n.totalOutstanding.toLocaleString() })
      ] }),
      /* @__PURE__ */ a("span", { children: [
        "Net Profit: ",
        /* @__PURE__ */ e("strong", { children: n.netProfit.toLocaleString() })
      ] })
    ] }) : /* @__PURE__ */ e("div", { className: "text-xs text-emerald-700", children: "Loading finance metrics..." })
  ] });
}
function k() {
  return /* @__PURE__ */ e("span", { className: "inline-flex items-center gap-1 rounded border border-dashed border-emerald-300 bg-emerald-50 px-2.5 py-0.5 text-xs font-medium text-emerald-800", children: "🧩 Invoices & Expenses" });
}
function j() {
  return /* @__PURE__ */ e("div", { className: "mt-3 rounded border border-dashed border-emerald-200 bg-emerald-50/60 p-2.5 text-xs text-emerald-800", children: "🧩 Client Billing & Estimates (Finance Plugin)" });
}
function L() {
  const [n, l] = i("invoices"), [s, h] = i(null), [b, f] = i([]), [g, N] = i([]), [y, v] = i([]), [o, p] = i(""), [u, S] = i(1e6), m = async () => {
    const [t, c, w, C] = await Promise.all([
      fetch("/api/v1/p/finance/summary", { headers: d() }).then((r) => r.ok ? r.json() : null),
      fetch("/api/v1/p/finance/invoices", { headers: d() }).then((r) => r.ok ? r.json() : []),
      fetch("/api/v1/p/finance/estimates", { headers: d() }).then((r) => r.ok ? r.json() : []),
      fetch("/api/v1/p/finance/expenses", { headers: d() }).then((r) => r.ok ? r.json() : [])
    ]);
    h(t), f(c), N(w), v(C);
  };
  x(() => {
    m();
  }, []);
  const I = async (t) => {
    t.preventDefault(), o.trim() && (await fetch("/api/v1/p/finance/invoices", {
      method: "POST",
      headers: d(!0),
      body: JSON.stringify({
        currency: "IDR",
        taxRate: 11,
        items: [{ description: o, quantity: 1, unitPrice: Number(u) }]
      })
    }), p(""), await m());
  }, P = async (t) => {
    const c = t.totalAmount - t.paidAmount;
    c <= 0 || (await fetch(`/api/v1/p/finance/invoices/${t.id}/payments`, {
      method: "POST",
      headers: d(!0),
      body: JSON.stringify({ amount: c, method: "BankTransfer" })
    }), await m());
  };
  return /* @__PURE__ */ a("div", { className: "space-y-6", children: [
    /* @__PURE__ */ a("div", { children: [
      /* @__PURE__ */ e("h1", { className: "text-2xl font-bold text-slate-900", children: "Finance, Billing & Payment" }),
      /* @__PURE__ */ e("p", { className: "text-sm text-slate-500", children: "Estimates, Invoices (11% Tax), Payments, and Profit/Loss." })
    ] }),
    s && /* @__PURE__ */ a("div", { className: "grid grid-cols-1 gap-4 sm:grid-cols-4", children: [
      /* @__PURE__ */ a("div", { className: "rounded-card border border-slate-200 bg-surface p-4", children: [
        /* @__PURE__ */ e("div", { className: "text-xs text-slate-500", children: "Total Invoiced" }),
        /* @__PURE__ */ e("div", { className: "mt-1 text-xl font-bold", children: s.totalInvoiced.toLocaleString() })
      ] }),
      /* @__PURE__ */ a("div", { className: "rounded-card border border-slate-200 bg-surface p-4", children: [
        /* @__PURE__ */ e("div", { className: "text-xs text-slate-500", children: "Collected" }),
        /* @__PURE__ */ e("div", { className: "mt-1 text-xl font-bold text-emerald-700", children: s.totalCollected.toLocaleString() })
      ] }),
      /* @__PURE__ */ a("div", { className: "rounded-card border border-slate-200 bg-surface p-4", children: [
        /* @__PURE__ */ e("div", { className: "text-xs text-slate-500", children: "Expenses" }),
        /* @__PURE__ */ e("div", { className: "mt-1 text-xl font-bold text-red-600", children: s.totalExpenses.toLocaleString() })
      ] }),
      /* @__PURE__ */ a("div", { className: "rounded-card border border-slate-200 bg-surface p-4", children: [
        /* @__PURE__ */ e("div", { className: "text-xs text-slate-500", children: "Net Profit" }),
        /* @__PURE__ */ e("div", { className: "mt-1 text-xl font-bold text-primary", children: s.netProfit.toLocaleString() })
      ] })
    ] }),
    /* @__PURE__ */ e("div", { className: "flex gap-4 border-b border-slate-200 text-sm", children: ["invoices", "estimates", "expenses"].map((t) => /* @__PURE__ */ e(
      "button",
      {
        type: "button",
        onClick: () => l(t),
        className: `pb-2 font-medium capitalize ${n === t ? "border-b-2 border-primary text-primary" : "text-slate-500"}`,
        children: t
      },
      t
    )) }),
    n === "invoices" && /* @__PURE__ */ a("div", { className: "space-y-4", children: [
      /* @__PURE__ */ a("form", { onSubmit: I, className: "flex flex-wrap gap-2", children: [
        /* @__PURE__ */ e(
          "input",
          {
            placeholder: "Item description...",
            value: o,
            onChange: (t) => p(t.target.value),
            className: "flex-1 min-w-[200px] rounded-control border border-slate-200 px-3 py-2 text-sm"
          }
        ),
        /* @__PURE__ */ e(
          "input",
          {
            type: "number",
            value: u,
            onChange: (t) => S(Number(t.target.value)),
            className: "w-40 rounded-control border border-slate-200 px-3 py-2 text-sm"
          }
        ),
        /* @__PURE__ */ e("button", { type: "submit", className: "rounded-control bg-primary px-4 py-2 text-sm font-medium text-white", children: "Create Invoice (+11% Tax)" })
      ] }),
      /* @__PURE__ */ e("div", { className: "rounded-card border border-slate-200 bg-surface overflow-hidden", children: /* @__PURE__ */ a("table", { className: "w-full text-left text-sm", children: [
        /* @__PURE__ */ e("thead", { className: "border-b border-slate-200 bg-slate-50 text-xs uppercase text-slate-500", children: /* @__PURE__ */ a("tr", { children: [
          /* @__PURE__ */ e("th", { className: "px-4 py-3", children: "Invoice" }),
          /* @__PURE__ */ e("th", { className: "px-4 py-3", children: "Total" }),
          /* @__PURE__ */ e("th", { className: "px-4 py-3", children: "Paid" }),
          /* @__PURE__ */ e("th", { className: "px-4 py-3", children: "Status" }),
          /* @__PURE__ */ e("th", { className: "px-4 py-3 text-right", children: "Action" })
        ] }) }),
        /* @__PURE__ */ e("tbody", { className: "divide-y divide-slate-100", children: b.map((t) => /* @__PURE__ */ a("tr", { children: [
          /* @__PURE__ */ e("td", { className: "px-4 py-3 font-mono text-xs font-semibold", children: t.invoiceNumber }),
          /* @__PURE__ */ a("td", { className: "px-4 py-3", children: [
            t.currency,
            " ",
            t.totalAmount.toLocaleString()
          ] }),
          /* @__PURE__ */ a("td", { className: "px-4 py-3", children: [
            t.currency,
            " ",
            t.paidAmount.toLocaleString()
          ] }),
          /* @__PURE__ */ e("td", { className: "px-4 py-3", children: /* @__PURE__ */ e("span", { className: "rounded bg-slate-100 px-2 py-0.5 text-xs", children: t.status }) }),
          /* @__PURE__ */ e("td", { className: "px-4 py-3 text-right", children: t.status !== "Paid" && /* @__PURE__ */ e(
            "button",
            {
              type: "button",
              onClick: () => P(t),
              className: "rounded bg-emerald-600 px-2.5 py-1 text-xs font-medium text-white",
              children: "Record Payment"
            }
          ) })
        ] }, t.id)) })
      ] }) })
    ] }),
    n === "estimates" && /* @__PURE__ */ a("div", { className: "rounded-card border border-slate-200 bg-surface p-4 text-sm text-slate-600", children: [
      "Total Estimates: ",
      g.length
    ] }),
    n === "expenses" && /* @__PURE__ */ a("div", { className: "rounded-card border border-slate-200 bg-surface p-4 text-sm text-slate-600", children: [
      "Total Expenses recorded: ",
      y.length
    ] })
  ] });
}
function F(n) {
  n.registerAddOnMenuItem({
    id: "finance-menu",
    pluginId: "finance",
    label: "Finance",
    path: "/p/finance",
    order: 1
  }), n.registerRoute({
    pluginId: "finance",
    path: "/p/finance",
    component: L
  }), n.registerSlotComponent({
    pluginId: "finance",
    slotName: "dashboard.widgets",
    id: "finance-widget",
    component: T,
    order: 1
  }), n.registerSlotComponent({
    pluginId: "finance",
    slotName: "project.details.tabs",
    id: "finance-project-tab",
    component: k,
    order: 1
  }), n.registerSlotComponent({
    pluginId: "finance",
    slotName: "client.details.tabs",
    id: "finance-client-tab",
    component: j,
    order: 1
  });
}
export {
  F as register
};
