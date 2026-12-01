import { Link } from 'react-router-dom';

export function TermsPage() {
  return (
    <div className="min-h-screen bg-canvas py-12 px-4">
      <div className="mx-auto max-w-3xl rounded-card border border-slate-200 bg-surface p-8 space-y-4">
        <div className="flex items-center justify-between border-b border-slate-100 pb-4">
          <h1 className="text-2xl font-bold text-slate-900">Syarat &amp; Ketentuan Layanan (Terms of Service)</h1>
          <Link to="/login" className="text-sm font-medium text-primary hover:underline">Kembali</Link>
        </div>
        <div className="space-y-3 text-sm text-slate-600 leading-relaxed">
          <p><strong>1. Ruang Lingkup Layanan:</strong> PM App menyediakan platform SaaS Multi-Tenant untuk manajemen proyek, kolaborasi tim, dan modul add-on komersial berlisensi.</p>
          <p><strong>2. Kuota Paket Free Core:</strong> Setiap workspace gratis memperoleh kuota standar (maksimal 10 anggota tim dan 2 GB penyimpanan) yang dapat ditingkatkan melalui lisensi modul.</p>
          <p><strong>3. Lisensi Plugin Komersial:</strong> Aktivasi modul berbayar dilakukan menggunakan nomor lisensi sekali pakai sesuai durasi yang disepakati (1 Bulan, 1 Tahun, atau Lifetime).</p>
          <p><strong>4. Larangan Penyalahgunaan:</strong> Pengguna dilarang mencoba menembus isolasi antar-tenant, menyalahgunakan API di luar batas wajar, atau memalsukan nomor lisensi.</p>
        </div>
      </div>
    </div>
  );
}

export function PrivacyPage() {
  return (
    <div className="min-h-screen bg-canvas py-12 px-4">
      <div className="mx-auto max-w-3xl rounded-card border border-slate-200 bg-surface p-8 space-y-4">
        <div className="flex items-center justify-between border-b border-slate-100 pb-4">
          <h1 className="text-2xl font-bold text-slate-900">Kebijakan Privasi &amp; Pelindungan Data</h1>
          <Link to="/login" className="text-sm font-medium text-primary hover:underline">Kembali</Link>
        </div>
        <div className="space-y-3 text-sm text-slate-600 leading-relaxed">
          <p><strong>1. Isolasi Data Perusahaan:</strong> Seluruh data operasional perusahaan (klien, proyek, tugas, catatan, dan modul plugin) diisolasi secara ketat di tingkat aplikasi dan database (PostgreSQL Row-Level Security).</p>
          <p><strong>2. Data yang Dikumpulkan:</strong> Platform menyimpan informasi akun, identitas workspace, data proyek yang Anda masukkan, serta rekam jejak audit (Audit Log) untuk keamanan dan kepatuhan.</p>
          <p><strong>3. Keamanan &amp; Retensi:</strong> Kata sandi di-hash menggunakan PBKDF2-SHA256. Pencadangan database dilakukan secara berkala dan data dapat diekspor atau dihapus sesuai permintaan resmi pemilik workspace.</p>
        </div>
      </div>
    </div>
  );
}
