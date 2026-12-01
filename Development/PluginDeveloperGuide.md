# Panduan Pembuatan Plugin Internal (PM App SDK v1)

Dokumen ini adalah panduan teknis lengkap langkah demi langkah beserta **contoh kode siap pakai (*code sample*)** untuk membuat plugin baru di repositori terpisah (Keputusan **D6**), mengacu pada implementasi nyata `pmapp/samples/ReferencePlugin`.

---

## 1. Langkah Pembentukan Plugin Baru (Step-by-Step)

Misalkan kita akan membuat plugin baru bernama **Tasks Checklist / Notes Plus** dengan `PluginId = "checklist"`:

### Langkah 1: Inisialisasi Struktur Repositori Plugin
Buat repositori baru `pm-plugin-checklist` dengan struktur berikut:

```text
pm-plugin-checklist/
├── backend/
│   ├── ChecklistPlugin.csproj    # Nama DLL wajib berakhiran *Plugin.dll
│   └── ChecklistPlugin.cs
└── frontend/
    ├── package.json
    ├── vite.config.ts
    └── src/
        └── index.tsx
```

Perintah inisialisasi:
```powershell
mkdir pm-plugin-checklist\backend, pm-plugin-checklist\frontend\src
dotnet new classlib -n ChecklistPlugin -o pm-plugin-checklist\backend -f net8.0
```

---

## 2. Implementasi Backend (.NET 8 + `PMApp.Plugin.Abstractions`)

### Langkah 2.1: Konfigurasi `ChecklistPlugin.csproj`
> [!IMPORTANT]
> Referensi ke `PMApp.Plugin.Abstractions` **wajib** memakai `<Private>false</Private>` dan `<ExcludeAssets>runtime</ExcludeAssets>` agar tidak terjadi konflik identitas tipe di dalam `AssemblyLoadContext`.

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>

  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <!-- Di lingkungan internal, arahkan ke private NuGet feed atau ProjectReference saat dev -->
    <PackageReference Include="PMApp.Plugin.Abstractions" Version="1.0.0">
      <Private>false</Private>
      <ExcludeAssets>runtime</ExcludeAssets>
    </PackageReference>
  </ItemGroup>

</Project>
```

### Langkah 2.2: Code Sample Backend (`ChecklistPlugin.cs`)
Implementasikan `IPlugin`, `IPluginDbMigration` (tabel wajib memiliki `tenant_id` dan PostgreSQL RLS), dan `IPluginPermissionProvider`:

```csharp
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PMApp.Plugin.Abstractions;

namespace ChecklistPlugin;

public sealed class ChecklistPluginEntry : IPlugin, IPluginDbMigration, IPluginPermissionProvider
{
    public PluginManifest Manifest => new(
        PluginId: "checklist",
        Name: "Smart Checklist",
        Version: "1.0.0",
        Description: "Checklist tambahan pada proyek & tugas.",
        RequiresCore: ">=1.0.0 <2.0.0",
        DefaultPrice: 49m);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Daftarkan service khusus plugin ke DI Container Core di sini
    }

    // 1. Migrasi Database (Dijalankan otomatis saat startup sebelum trafik masuk)
    public async Task ApplyMigrationsAsync(NpgsqlConnection adminConnection, CancellationToken ct = default)
    {
        const string sql = """
            CREATE TABLE IF NOT EXISTS plugin_checklist_items (
                id uuid PRIMARY KEY,
                tenant_id uuid NOT NULL,
                project_id uuid NOT NULL,
                title varchar(250) NOT NULL,
                is_done boolean NOT NULL DEFAULT false,
                created_at timestamptz NOT NULL DEFAULT now()
            );
            CREATE INDEX IF NOT EXISTS ix_plugin_checklist_tenant ON plugin_checklist_items (tenant_id, project_id);

            -- WAJIB: Beri hak ke role aplikasi non-superuser & aktifkan RLS
            GRANT SELECT, INSERT, UPDATE, DELETE ON plugin_checklist_items TO pmapp_app;

            ALTER TABLE plugin_checklist_items ENABLE ROW LEVEL SECURITY;
            ALTER TABLE plugin_checklist_items FORCE ROW LEVEL SECURITY;
            DROP POLICY IF EXISTS tenant_isolation_plugin_checklist ON plugin_checklist_items;
            CREATE POLICY tenant_isolation_plugin_checklist ON plugin_checklist_items
                USING (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);
            """;

        await using var cmd = new NpgsqlCommand(sql, adminConnection);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // 2. Daftarkan Hak Akses RBAC (Hanya muncul di UI Tenant jika lisensi Active & toggle ON)
    public IReadOnlyList<PluginPermissionDefinition> GetPermissions() =>
    [
        new("checklist.view", "View Smart Checklists", "Smart Checklist"),
        new("checklist.manage", "Manage Smart Checklists", "Smart Checklist")
    ];

    // 3. Pemetaan Endpoint (Otomatis berada di /api/v1/p/checklist/* dan dijaga Entitlement Gate)
    public void MapEndpoints(IEndpointRouteBuilder pluginGroup)
    {
        pluginGroup.MapGet("/projects/{projectId:guid}/items", async (Guid projectId, ITenantContext tenant, IConfiguration cfg) =>
        {
            var connStr = cfg.GetConnectionString("Default")!;
            await using var conn = new NpgsqlConnection(connStr);
            await conn.OpenAsync();

            // Set session tenant_id agar PostgreSQL RLS aktif pada koneksi ini
            await using var setCmd = new NpgsqlCommand("SELECT set_config('app.current_tenant_id', @tid, false)", conn);
            setCmd.Parameters.AddWithValue("tid", tenant.CurrentTenantId.ToString());
            await setCmd.ExecuteNonQueryAsync();

            await using var cmd = new NpgsqlCommand(
                "SELECT id, title, is_done FROM plugin_checklist_items WHERE project_id = @pid ORDER BY created_at DESC", conn);
            cmd.Parameters.AddWithValue("pid", projectId);

            await using var reader = await cmd.ExecuteReaderAsync();
            var items = new List<object>();
            while (await reader.ReadAsync())
            {
                items.Add(new { id = reader.GetGuid(0), title = reader.GetString(1), isDone = reader.GetBoolean(2) });
            }
            return Results.Ok(items);
        });

        pluginGroup.MapPost("/projects/{projectId:guid}/items", async (Guid projectId, CreateItemReq req, ITenantContext tenant, IConfiguration cfg) =>
        {
            var connStr = cfg.GetConnectionString("Default")!;
            await using var conn = new NpgsqlConnection(connStr);
            await conn.OpenAsync();

            await using var setCmd = new NpgsqlCommand("SELECT set_config('app.current_tenant_id', @tid, false)", conn);
            setCmd.Parameters.AddWithValue("tid", tenant.CurrentTenantId.ToString());
            await setCmd.ExecuteNonQueryAsync();

            var id = Guid.NewGuid();
            await using var cmd = new NpgsqlCommand(
                "INSERT INTO plugin_checklist_items (id, tenant_id, project_id, title) VALUES (@id, @tid, @pid, @title)", conn);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("tid", tenant.CurrentTenantId);
            cmd.Parameters.AddWithValue("pid", projectId);
            cmd.Parameters.AddWithValue("title", req.Title.Trim());
            await cmd.ExecuteNonQueryAsync();

            return Results.Created($"/api/v1/p/checklist/projects/{projectId}/items/{id}", new { id, title = req.Title, isDone = false });
        });
    }

    public sealed record CreateItemReq(string Title);
}
```

---

## 3. Implementasi Frontend (`Vite Library Mode` + `@pmapp/plugin-sdk`)

### Langkah 3.1: `frontend/package.json` & `frontend/vite.config.ts`
```json
{
  "name": "pmapp-plugin-checklist",
  "private": true,
  "version": "1.0.0",
  "type": "module",
  "scripts": { "build": "vite build" },
  "devDependencies": {
    "@types/react": "^18.3.12",
    "@vitejs/plugin-react": "^4.3.4",
    "react": "^18.3.1",
    "typescript": "^5.6.3",
    "vite": "^5.4.11"
  }
}
```

```ts
// frontend/vite.config.ts
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  build: {
    lib: {
      entry: 'src/index.tsx',
      formats: ['es'],
      fileName: () => 'index.es.js',
    },
    rollupOptions: {
      // WAJIB: Eksternalisasi React agar memakai instance bersama dari Core.Web importmap
      external: ['react', 'react-dom', 'react/jsx-runtime'],
    },
  },
});
```

### Langkah 3.2: Code Sample Frontend (`frontend/src/index.tsx`)
```tsx
import { useEffect, useState } from 'react';
import type { FrontendPluginContext } from '@pmapp/plugin-sdk';

function ChecklistDashboardWidget({ tenantId }: { tenantId?: string }) {
  return (
    <div className="rounded-card border border-indigo-200 bg-indigo-50 p-4">
      <div className="text-sm font-semibold text-indigo-900">Smart Checklist</div>
      <div className="mt-1 text-xs text-indigo-700">Aktif untuk tenant {tenantId}</div>
    </div>
  );
}

function ChecklistProjectTab({ projectId }: { projectId?: string }) {
  return (
    <span className="inline-flex items-center gap-1 rounded border border-dashed border-indigo-300 bg-indigo-50 px-2.5 py-0.5 text-xs font-medium text-indigo-700">
      🧩 Checklist ({projectId?.slice(0, 6)})
    </span>
  );
}

function ChecklistPage() {
  const [status, setStatus] = useState('Ready');
  useEffect(() => {
    setStatus('Checklist Plugin Loaded');
  }, []);
  return (
    <div className="rounded-card border border-slate-200 bg-surface p-6">
      <h1 className="text-xl font-bold text-slate-900">Smart Checklist</h1>
      <p className="mt-1 text-sm text-slate-500">{status}</p>
    </div>
  );
}

// Entry point wajib yang dipanggil oleh Core.Web ExtensionRegistry
export function register(ctx: FrontendPluginContext) {
  ctx.registerAddOnMenuItem({
    id: 'checklist-menu',
    pluginId: 'checklist',
    label: 'Smart Checklist',
    path: '/p/checklist',
    order: 20,
  });

  ctx.registerRoute({
    pluginId: 'checklist',
    path: '/p/checklist',
    component: ChecklistPage,
  });

  ctx.registerSlotComponent({
    pluginId: 'checklist',
    slotName: 'dashboard.widgets',
    id: 'checklist-widget',
    component: ChecklistDashboardWidget,
  });

  ctx.registerSlotComponent({
    pluginId: 'checklist',
    slotName: 'project.details.tabs',
    id: 'checklist-project-tab',
    component: ChecklistProjectTab,
  });
}
```

---

## 4. Build, Uji & Integrasi ke Rilis Platform

1. **Build Backend & Frontend Plugin**:
   ```powershell
   dotnet publish backend\ChecklistPlugin.csproj -c Release -o dist\checklist
   cd frontend; npm.cmd install; npm.cmd run build
   Copy-Item dist\index.es.js ..\dist\checklist\frontend\index.es.js -Force
   ```
2. **Struktur Akhir di Folder Rilis Platform (`/app/plugins/checklist/`)**:
   ```text
   /app/plugins/checklist/
   ├── ChecklistPlugin.dll
   └── frontend/
       └── index.es.js
   ```
3. **Alur Aktivasi di Platform**:
   * Saat platform start, `PluginStartupLoader` mendeteksi `ChecklistPlugin.dll`, menjalankan `ApplyMigrationsAsync`, dan mendaftarkannya ke `plugin_catalog`.
   * Super Admin men-generate nomor lisensi (`PLG-CHEC-2026-...`) di Konsol Admin Platform.
   * Admin Tenant menginput nomor lisensi → Invoice `Paid` terbit → Super Admin klik **Approve** → menu **Smart Checklist** dan seluruh `<ExtensionSlot />` langsung aktif untuk tenant tersebut.
