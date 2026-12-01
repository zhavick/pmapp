import { useEffect, useState } from 'react';
import type { FrontendPluginContext } from '../../../src/PluginSdk.Web';

function RefDashboardWidget({ tenantId }: { tenantId?: string }) {
  return (
    <div className="rounded-card border border-indigo-200 bg-indigo-50 p-4">
      <div className="text-sm font-semibold text-indigo-900">Reference Plugin Widget</div>
      <div className="mt-1 text-xs text-indigo-700">
        Loaded dynamically via ExtensionSlot (tenant: {tenantId || 'active'}).
      </div>
    </div>
  );
}

function RefProjectTab({ projectId }: { projectId?: string }) {
  return (
    <span className="inline-flex items-center gap-1 rounded border border-dashed border-indigo-300 bg-indigo-50 px-2.5 py-0.5 text-xs font-medium text-indigo-700">
      🧩 Ref Items (Project {projectId?.slice(0, 6)})
    </span>
  );
}

function RefClientTab({ clientId }: { clientId?: string }) {
  return (
    <div className="mt-3 rounded border border-dashed border-indigo-200 bg-indigo-50/60 p-2.5 text-xs text-indigo-800">
      🧩 Reference Plugin Client Tab (Client {clientId?.slice(0, 6)})
    </div>
  );
}

function RefTaskRightPanel({ taskId }: { taskId?: string }) {
  return (
    <div className="rounded border border-dashed border-indigo-200 bg-indigo-50/60 p-3 text-xs text-indigo-800">
      🧩 Reference Plugin Task Panel (Task {taskId?.slice(0, 6)})
    </div>
  );
}

function RefPage() {
  const [items, setItems] = useState<{ id: string; name: string }[]>([]);
  const [name, setName] = useState('');

  const load = async () => {
    const token = localStorage.getItem('pmapp_access_token');
    const res = await fetch('/api/v1/p/ref/items', {
      headers: token ? { Authorization: `Bearer ${token}` } : {},
    });
    if (res.ok) setItems(await res.json());
  };

  useEffect(() => {
    load();
  }, []);

  const addItem = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!name.trim()) return;
    const token = localStorage.getItem('pmapp_access_token');
    const res = await fetch('/api/v1/p/ref/items', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
      },
      body: JSON.stringify({ name }),
    });
    if (res.ok) {
      setName('');
      await load();
    }
  };

  return (
    <div className="space-y-4">
      <div>
        <h1 className="text-2xl font-bold text-slate-900">Reference Add-on</h1>
        <p className="text-sm text-slate-500">Halaman plugin contoh yang dimuat dinamis dari bundle ES module.</p>
      </div>
      <form onSubmit={addItem} className="flex gap-2 max-w-md">
        <input
          value={name}
          onChange={(e) => setName(e.target.value)}
          placeholder="New reference item..."
          className="flex-1 rounded-control border border-slate-200 px-3 py-2 text-sm"
        />
        <button type="submit" className="rounded-control bg-primary px-4 py-2 text-sm font-medium text-white">
          Add
        </button>
      </form>
      <div className="rounded-card border border-slate-200 bg-surface p-4 space-y-2 max-w-md">
        {items.length === 0 ? (
          <p className="text-sm text-slate-400">Belum ada item.</p>
        ) : (
          items.map((it) => (
            <div key={it.id} className="rounded border border-slate-100 bg-slate-50 px-3 py-2 text-sm text-slate-800">
              {it.name}
            </div>
          ))
        )}
      </div>
    </div>
  );
}

export function register(ctx: FrontendPluginContext) {
  ctx.registerAddOnMenuItem({
    id: 'ref-menu',
    pluginId: 'ref',
    label: 'Reference Add-on',
    path: '/p/ref',
    order: 10,
  });

  ctx.registerRoute({
    pluginId: 'ref',
    path: '/p/ref',
    component: RefPage,
  });

  ctx.registerSlotComponent({
    pluginId: 'ref',
    slotName: 'dashboard.widgets',
    id: 'ref-widget',
    component: RefDashboardWidget,
    order: 10,
  });

  ctx.registerSlotComponent({
    pluginId: 'ref',
    slotName: 'project.details.tabs',
    id: 'ref-project-tab',
    component: RefProjectTab,
    order: 10,
  });

  ctx.registerSlotComponent({
    pluginId: 'ref',
    slotName: 'client.details.tabs',
    id: 'ref-client-tab',
    component: RefClientTab,
    order: 10,
  });

  ctx.registerSlotComponent({
    pluginId: 'ref',
    slotName: 'task.view.right_panel',
    id: 'ref-task-panel',
    component: RefTaskRightPanel,
    order: 10,
  });
}
