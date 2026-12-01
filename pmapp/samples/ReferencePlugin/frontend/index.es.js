import { jsxs as n, jsx as r } from "react/jsx-runtime";
import { useState as s, useEffect as m } from "react";
function c({ tenantId: e }) {
  return /* @__PURE__ */ n("div", { className: "rounded-card border border-indigo-200 bg-indigo-50 p-4", children: [
    /* @__PURE__ */ r("div", { className: "text-sm font-semibold text-indigo-900", children: "Reference Plugin Widget" }),
    /* @__PURE__ */ n("div", { className: "mt-1 text-xs text-indigo-700", children: [
      "Loaded dynamically via ExtensionSlot (tenant: ",
      e || "active",
      ")."
    ] })
  ] });
}
function p({ projectId: e }) {
  return /* @__PURE__ */ n("span", { className: "inline-flex items-center gap-1 rounded border border-dashed border-indigo-300 bg-indigo-50 px-2.5 py-0.5 text-xs font-medium text-indigo-700", children: [
    "🧩 Ref Items (Project ",
    e == null ? void 0 : e.slice(0, 6),
    ")"
  ] });
}
function g({ clientId: e }) {
  return /* @__PURE__ */ n("div", { className: "mt-3 rounded border border-dashed border-indigo-200 bg-indigo-50/60 p-2.5 text-xs text-indigo-800", children: [
    "🧩 Reference Plugin Client Tab (Client ",
    e == null ? void 0 : e.slice(0, 6),
    ")"
  ] });
}
function f({ taskId: e }) {
  return /* @__PURE__ */ n("div", { className: "rounded border border-dashed border-indigo-200 bg-indigo-50/60 p-3 text-xs text-indigo-800", children: [
    "🧩 Reference Plugin Task Panel (Task ",
    e == null ? void 0 : e.slice(0, 6),
    ")"
  ] });
}
function u() {
  const [e, l] = s([]), [i, o] = s(""), d = async () => {
    const t = localStorage.getItem("pmapp_access_token"), a = await fetch("/api/v1/p/ref/items", {
      headers: t ? { Authorization: `Bearer ${t}` } : {}
    });
    a.ok && l(await a.json());
  };
  return m(() => {
    d();
  }, []), /* @__PURE__ */ n("div", { className: "space-y-4", children: [
    /* @__PURE__ */ n("div", { children: [
      /* @__PURE__ */ r("h1", { className: "text-2xl font-bold text-slate-900", children: "Reference Add-on" }),
      /* @__PURE__ */ r("p", { className: "text-sm text-slate-500", children: "Halaman plugin contoh yang dimuat dinamis dari bundle ES module." })
    ] }),
    /* @__PURE__ */ n("form", { onSubmit: async (t) => {
      if (t.preventDefault(), !i.trim()) return;
      const a = localStorage.getItem("pmapp_access_token");
      (await fetch("/api/v1/p/ref/items", {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          ...a ? { Authorization: `Bearer ${a}` } : {}
        },
        body: JSON.stringify({ name: i })
      })).ok && (o(""), await d());
    }, className: "flex gap-2 max-w-md", children: [
      /* @__PURE__ */ r(
        "input",
        {
          value: i,
          onChange: (t) => o(t.target.value),
          placeholder: "New reference item...",
          className: "flex-1 rounded-control border border-slate-200 px-3 py-2 text-sm"
        }
      ),
      /* @__PURE__ */ r("button", { type: "submit", className: "rounded-control bg-primary px-4 py-2 text-sm font-medium text-white", children: "Add" })
    ] }),
    /* @__PURE__ */ r("div", { className: "rounded-card border border-slate-200 bg-surface p-4 space-y-2 max-w-md", children: e.length === 0 ? /* @__PURE__ */ r("p", { className: "text-sm text-slate-400", children: "Belum ada item." }) : e.map((t) => /* @__PURE__ */ r("div", { className: "rounded border border-slate-100 bg-slate-50 px-3 py-2 text-sm text-slate-800", children: t.name }, t.id)) })
  ] });
}
function v(e) {
  e.registerAddOnMenuItem({
    id: "ref-menu",
    pluginId: "ref",
    label: "Reference Add-on",
    path: "/p/ref",
    order: 10
  }), e.registerRoute({
    pluginId: "ref",
    path: "/p/ref",
    component: u
  }), e.registerSlotComponent({
    pluginId: "ref",
    slotName: "dashboard.widgets",
    id: "ref-widget",
    component: c,
    order: 10
  }), e.registerSlotComponent({
    pluginId: "ref",
    slotName: "project.details.tabs",
    id: "ref-project-tab",
    component: p,
    order: 10
  }), e.registerSlotComponent({
    pluginId: "ref",
    slotName: "client.details.tabs",
    id: "ref-client-tab",
    component: g,
    order: 10
  }), e.registerSlotComponent({
    pluginId: "ref",
    slotName: "task.view.right_panel",
    id: "ref-task-panel",
    component: f,
    order: 10
  });
}
export {
  v as register
};
