# SUNBOARD — MASTER IMPLEMENTATION PLAN

> Dokumen utama spesifikasi produk, arsitektur, tahapan implementasi, dan kriteria penerimaan untuk Sunboard.
>
> Status awal repository berdasarkan pemeriksaan screenshot: project WPF `Sunboard` sudah dibuat, solution `Sunboard.slnx` tersedia, dan `dotnet build Sunboard.slnx` berhasil dengan target `net10.0-windows`. Folder dasar `Commands`, `Models`, `Resources`, `Services`, `ViewModels`, `Views`, serta `Tests` sudah tersedia. File ini menjadi sumber acuan utama untuk implementasi berikutnya.

---

## 1. Ringkasan Produk

**Nama produk:** Sunboard  
**Jenis aplikasi:** Native Windows desktop soundboard  
**Platform target:** Windows 10 dan Windows 11, x64  
**Framework:** C# / .NET 10 / WPF  
**Pola UI:** MVVM  
**Tujuan utama:** Memutar efek suara dengan cepat menggunakan numpad laptop atau shortcut keyboard global, termasuk ketika aplikasi lain sedang aktif.

Sunboard harus terasa seperti soundboard desktop yang responsif dan sederhana. Pengguna dapat mengimpor koleksi suara sendiri, mengatur tombol pemicu, mengelompokkan suara, dan memutar beberapa suara secara bersamaan. Aplikasi dapat tetap berjalan di system tray.

Sunboard bukan aplikasi web, bukan Electron, dan tidak memerlukan server atau koneksi internet untuk penggunaan normal.

### 1.1 Prinsip produk

1. **Low overhead:** tidak membawa browser engine, backend service, atau dependency yang tidak diperlukan.
2. **Fast trigger:** jeda antara penekanan tombol dan audio mulai harus serendah mungkin.
3. **Reliable playback:** pemutaran banyak suara tidak boleh membuat UI macet atau membocorkan resource.
4. **Predictable controls:** shortcut harus jelas, dapat diubah, dan tidak mengganggu pengetikan normal.
5. **User-owned library:** file audio milik pengguna tidak boleh dihapus diam-diam.
6. **Graceful failure:** perangkat audio yang dicabut atau file yang hilang tidak boleh membuat aplikasi crash.
7. **Incremental delivery:** setiap fase harus buildable dan dapat diuji sebelum fase berikutnya dimulai.

---

## 2. Ruang Lingkup

### 2.1 Fitur wajib

- Dashboard soundboard dengan layout grid.
- Import file audio.
- Play sound melalui klik tile.
- Global numpad shortcut.
- Custom keyboard shortcut.
- Perbedaan identitas tombol numpad dan number row.
- Multi-sound playback.
- Stop per sound dan Stop All.
- Master volume dan per-sound volume.
- Mute/unmute.
- Pemilihan perangkat audio output.
- Dual output: speaker/headset dan perangkat virtual secara bersamaan.
- System tray.
- Minimize to tray dan konfigurasi perilaku tombol Close.
- Optional startup saat user login.
- Penyimpanan konfigurasi lokal berbasis JSON.
- Pencarian dan pengelompokan sound.
- Build dan publish portable/self-contained executable.

### 2.2 Fitur yang bukan prioritas MVP

Fitur berikut jangan dikerjakan sebelum seluruh fitur wajib stabil:

- Cloud sync.
- Akun pengguna atau login.
- Telemetry/analytics.
- Download sound dari internet.
- Marketplace sound.
- Recording audio.
- Audio editor atau waveform editor.
- Plugin pihak ketiga.
- Macro keyboard kompleks.
- Profile otomatis berdasarkan aplikasi foreground.

### 2.3 Batasan virtual microphone

Sunboard tidak membuat driver microphone virtual sendiri. Untuk mengirim suara ke Discord, game, atau meeting, pengguna perlu memasang perangkat virtual audio pihak ketiga seperti VB-CABLE.

Konsep routing:
1. Sunboard mengirim audio ke endpoint output speaker/headset.
2. Sunboard juga dapat mengirim audio ke endpoint playback virtual cable.
3. Aplikasi komunikasi memilih endpoint recording/virtual cable yang sesuai sebagai microphone input.

Jangan menyebut fitur ini sebagai “Sunboard creates a virtual microphone”. Istilah yang benar adalah **virtual audio device routing**, dengan driver virtual terpasang secara terpisah oleh pengguna.

---

## 3. Teknologi dan Dependency

### 3.1 Stack

| Area | Teknologi |
|---|---|
| Bahasa | C# |
| Framework | .NET 10 |
| Desktop UI | WPF |
| Target framework | `net10.0-windows` |
| Architecture | MVVM |
| Audio | NAudio |
| Settings | `System.Text.Json` |
| Global keyboard | Windows `WH_KEYBOARD_LL` |
| Tray | WPF/Win32 NotifyIcon integration atau dependency kecil yang terawat |
| Logging | Microsoft.Extensions.Logging atau logger ringan |
| Testing | xUnit |
| Packaging | `dotnet publish`, self-contained, win-x64 |

### 3.2 Aturan dependency

- Pilih versi package stabil yang kompatibel dengan .NET 10.
- Catat package dan versi di README.
- Jangan menambahkan framework MVVM besar jika implementasi sederhana dengan `INotifyPropertyChanged`, `ICommand`, dan base classes sudah cukup.
- Hindari dependency UI yang tidak dibutuhkan.
- Evaluasi kebutuhan decoder OGG secara eksplisit; jangan mengklaim format didukung jika decoder belum ditambahkan dan diuji.
- Untuk setiap package baru, jelaskan alasan teknisnya di ringkasan fase.

### 3.3 Audio format

Target format impor:

- WAV
- MP3
- OGG Vorbis

Jika format tertentu memerlukan decoder tambahan, tambahkan dependency yang sesuai dan dokumentasikan. Validasi format berdasarkan kemampuan decoder aktual, bukan hanya ekstensi file.

Format yang belum didukung harus menghasilkan pesan yang informatif, bukan crash.

---

## 4. Struktur Repository yang Diharapkan

Pertahankan struktur yang sudah dibuat. Tambahkan file seperlunya, jangan membuat folder duplikat atau memindahkan file template tanpa alasan.

```text
Sunboard/
├── Sunboard.slnx
├── README.md
├── plan.md
├── Sunboard/
│   ├── Sunboard.csproj
│   ├── App.xaml
│   ├── App.xaml.cs
│   ├── AssemblyInfo.cs
│   ├── MainWindow.xaml
│   ├── MainWindow.xaml.cs
│   ├── Commands/
│   │   ├── RelayCommand.cs
│   │   └── AsyncRelayCommand.cs
│   ├── Models/
│   │   ├── SoundItem.cs
│   │   ├── SoundCategory.cs
│   │   ├── ShortcutBinding.cs
│   │   ├── AudioDeviceInfo.cs
│   │   ├── AppSettings.cs
│   │   └── PlaybackSession.cs
│   ├── Services/
│   │   ├── AudioService.cs
│   │   ├── AudioDeviceService.cs
│   │   ├── KeyboardHookService.cs
│   │   ├── ShortcutService.cs
│   │   ├── SoundLibraryService.cs
│   │   ├── SettingsService.cs
│   │   ├── TrayService.cs
│   │   ├── StartupService.cs
│   │   └── LoggingService.cs
│   ├── ViewModels/
│   │   ├── ViewModelBase.cs
│   │   ├── MainViewModel.cs
│   │   ├── SoundTileViewModel.cs
│   │   ├── SettingsViewModel.cs
│   │   └── LibraryViewModel.cs
│   ├── Views/
│   │   ├── MainWindow.xaml
│   │   ├── SettingsWindow.xaml
│   │   ├── SoundEditorWindow.xaml
│   │   └── Controls/
│   │       ├── SoundTile.xaml
│   │       └── VolumeControl.xaml
│   └── Resources/
│       ├── Styles/
│       │   ├── Colors.xaml
│       │   ├── Controls.xaml
│       │   └── Typography.xaml
│       └── Icons/
├── Tests/
│   └── Sunboard.Tests/
│       ├── Sunboard.Tests.csproj
│       ├── SettingsServiceTests.cs
│       ├── SoundLibraryServiceTests.cs
│       └── ShortcutValidationTests.cs
└── .gitignore
```

Catatan:
- Struktur di atas adalah target bertahap, bukan perintah untuk membuat semua file kosong sekaligus.
- `MainWindow.xaml` dan `MainWindow.xaml.cs` yang dibuat template boleh tetap di root project WPF. Jangan membuat duplikat di `Views/` sampai diputuskan dan dipindahkan secara konsisten.
- Jika memilih menempatkan MainWindow di root project, sesuaikan struktur dokumentasi dan namespace dengan kondisi aktual.
- `Tests/` saat ini mungkin baru berupa folder kosong. Buat test project pada fase yang relevan.

---

## 5. Arsitektur Aplikasi

### 5.1 Layer

**Presentation**
- WPF Views.
- ViewModels.
- Commands.
- Resource dictionaries dan styles.

**Domain / Models**
- SoundItem.
- ShortcutBinding.
- AppSettings.
- AudioDeviceInfo.
- PlaybackSession.

**Services**
- Audio playback dan routing.
- Keyboard hook dan shortcut mapping.
- Library dan file management.
- JSON settings.
- Tray dan startup.

### 5.2 Aturan dependensi

- View tidak boleh mengakses NAudio secara langsung.
- ViewModel memanggil service melalui interface atau abstraksi yang jelas.
- AudioService tidak boleh bergantung pada WPF controls.
- KeyboardHookService tidak boleh mengetahui detail tampilan tile.
- SettingsService hanya bertanggung jawab untuk serialisasi dan persistensi.
- Semua service yang memiliki unmanaged/native resource harus menyediakan lifecycle disposal yang benar.
- Hindari service locator atau static global state yang tidak perlu.

### 5.3 Threading

- UI hanya diperbarui melalui WPF Dispatcher jika callback berasal dari thread lain.
- Audio playback tidak boleh berjalan dengan operasi blocking di UI thread.
- Keyboard hook callback harus sangat singkat; jangan melakukan file I/O, decoding, atau operasi berat di callback.
- Pekerjaan berat dilakukan di worker thread.
- Semua event handler harus dilepas saat service/application ditutup.

---

## 6. Spesifikasi UI/UX

### 6.1 Arah visual

- Dark theme modern, bersih, profesional.
- Desktop-first, bukan web-like layout.
- Panel dan tile memiliki kontras yang baik.
- Gunakan spacing konsisten.
- Hindari blur berat, animasi berlebihan, dan efek visual yang membebani.
- Pastikan tampilan tetap layak pada resolusi laptop umum.
- Dukungan scaling Windows/DPI.
- Keyboard focus dan accessibility tidak boleh diabaikan.

### 6.2 Main window

Komponen utama:

1. **Sidebar**
   - Sunboard logo/name.
   - Soundboard.
   - Library atau Categories.
   - Settings.
   - Versi aplikasi pada area bawah, bila tersedia.

2. **Header**
   - Judul halaman.
   - Search field.
   - Import Sound action.
   - Pilihan kategori/filter.

3. **Audio control strip**
   - Master volume.
   - Mute/unmute.
   - Stop All.
   - Output mode indicator.

4. **Sound grid**
   - Responsive grid.
   - Tile menampilkan nama sound.
   - Shortcut ditampilkan jelas.
   - State playing ditampilkan secara visual.
   - Tile dapat dipicu dengan mouse.
   - Konteks menu untuk edit, rename, reassign shortcut, dan remove.

5. **Status**
   - Jumlah sound.
   - Output device ringkas.
   - Status shortcut enabled/disabled.

### 6.3 Sound tile

Setiap tile sekurangnya menampilkan:
- Nama sound.
- Shortcut.
- Warna/aksen kategori.
- Indikator playing.
- Tombol atau context menu untuk edit.
- Volume per sound dapat diakses tanpa memenuhi tile dengan kontrol yang selalu terlihat.

### 6.4 Empty state

Jika belum ada sound:
- Tampilkan penjelasan singkat.
- Sediakan tombol Import Sounds.
- Jangan menampilkan error atau grid kosong tanpa arahan.

### 6.5 Settings

Kelompok pengaturan:
- Audio devices.
- Output routing.
- Keyboard shortcuts.
- Playback.
- System tray.
- Startup.
- Library location.
- About/version.

---

## 7. Sound Library dan File Management

### 7.1 Import

- Gunakan Windows file picker.
- Multi-select file diperbolehkan.
- Validasi file dan decoder.
- Cegah penambahan file duplikat berdasarkan path canonical atau identitas file yang sesuai.
- Tampilkan error per file jika batch import sebagian gagal.
- Jangan memblokir UI saat file diperiksa.

### 7.2 Penyimpanan file

Pilihan awal yang disarankan:
- Simpan referensi path asli ke file audio.
- Sediakan opsi “Copy into Sunboard Library” sebagai pilihan eksplisit.
- Jika file dipindah atau hilang, tampilkan status missing dan tawarkan relink.
- Jangan menghapus file sumber ketika item library dihapus.
- Folder data aplikasi berada di `%AppData%\Sunboard\`.
- Jika audio disalin ke folder library aplikasi, gunakan subfolder yang jelas seperti `%LocalAppData%\Sunboard\Sounds\` atau folder yang dipilih pengguna.

### 7.3 Operasi library

- Add/import.
- Rename.
- Change category.
- Change tile color.
- Assign shortcut.
- Adjust per-sound volume.
- Remove from Sunboard.
- Relink missing file.
- Optional duplicate sound entry jika memang dibutuhkan.

---

## 8. Model Data dan Settings

### 8.1 SoundItem

Field minimal:
- `Id`: GUID/string stabil.
- `Name`: nama yang ditampilkan.
- `FilePath`: lokasi file.
- `Shortcut`: shortcut opsional.
- `CategoryId`: kategori opsional.
- `TileColor`: warna aksen.
- `Volume`: nilai normalisasi 0.0–1.0.
- `IsEnabled`: apakah sound dapat dipicu.
- `DateAdded`: tanggal ditambahkan.

Jangan simpan data playback sementara ke settings.

### 8.2 ShortcutBinding

Field minimal:
- `Id`.
- `Key`: representasi tombol.
- `Modifiers`: Ctrl/Alt/Shift/Win bila didukung.
- `TargetSoundId` atau `Action`.
- `IsEnabled`.
- `DisplayText`.

Pisahkan action global seperti Stop All dan Mute dari shortcut yang mengarah ke sound tertentu.

### 8.3 AppSettings

Simpan:
- SchemaVersion.
- MasterVolume.
- IsMuted.
- Sound library metadata.
- Shortcut mappings.
- Selected primary output device.
- Selected secondary output device.
- Output routing mode.
- Maximum simultaneous voices.
- Tray behavior.
- StartWithWindows.
- CloseToTray.
- Library directory.

### 8.4 Ketahanan settings

- Gunakan `System.Text.Json`.
- Buat default settings jika file belum ada.
- Jika JSON rusak, jangan overwrite file rusak tanpa backup.
- Buat backup sebelum migrasi schema.
- Terapkan versioned migration.
- Simpan secara atomic: tulis file sementara lalu replace/rename.
- Jangan menyimpan informasi sensitif karena aplikasi tidak memerlukannya.

---

## 9. Audio Engine

### 9.1 Fungsi utama

AudioService harus menyediakan API konseptual seperti:
- `PlayAsync(soundId)`
- `Stop(soundId)`
- `StopAll()`
- `SetMasterVolume(value)`
- `SetSoundVolume(soundId, value)`
- `SetMuted(isMuted)`
- `GetPlaybackState(soundId)`

Nama dan signature boleh disesuaikan dengan implementasi NAudio yang dipilih.

### 9.2 Multi-sound playback

- Beberapa suara dapat diputar bersamaan.
- Batasi jumlah voice aktif melalui setting.
- Ketika batas tercapai, terapkan kebijakan yang konsisten (misalnya menolak trigger baru atau menghentikan voice tertua) dan dokumentasikan.
- Trigger berulang tidak boleh membuat object audio menumpuk.
- Per sound volume dan master volume diterapkan konsisten.
- Stop All menghentikan seluruh voice pada seluruh output yang dikelola.

### 9.3 Latency dan caching

- Jangan membaca dan decode file dari disk pada setiap keypress jika hal itu menimbulkan latency tinggi.
- Evaluasi preloading atau cache decoded audio.
- Cache harus bounded dan memiliki strategi eviction.
- File besar tidak boleh menyebabkan seluruh library dimuat ke RAM.
- Ukur latency secara nyata; jangan menyatakan angka performa tanpa benchmark.

### 9.4 Lifecycle

- Setiap reader, stream, output device, callback, event, dan handle harus dilepas.
- Tangani device removal.
- Tangani output initialization failure.
- Hindari deadlock saat Stop All dan shutdown.
- Jangan mengakses object audio yang sudah disposed.
- Semua playback session harus memiliki lifecycle yang dapat dilacak.

---

## 10. Output Audio dan Dual Routing

### 10.1 Mode

- Main Output Only.
- Secondary Output Only.
- Both Outputs.

### 10.2 Device selection

- Enumerasi output device Windows.
- Tampilkan nama endpoint yang dapat dipahami pengguna.
- Persist pilihan device dengan identifier stabil yang tersedia dari API.
- Saat device hilang, tandai unavailable.
- Jangan otomatis mengganti Windows default output tanpa persetujuan pengguna.

### 10.3 Both mode

- Audio yang sama dikirim ke main dan secondary endpoint.
- Sinkronisasi kedua endpoint sebaik mungkin, tetapi dokumentasikan bahwa latency antar-device dapat berbeda.
- Jika secondary gagal, main tetap berfungsi.
- Jika main gagal, secondary tetap berfungsi jika memungkinkan.
- UI harus memperlihatkan status endpoint yang bermasalah.

### 10.4 Virtual cable setup

Dokumentasi pengguna harus menjelaskan:
1. Pasang driver virtual audio dari vendor tepercaya secara terpisah.
2. Pilih endpoint playback virtual sebagai Secondary Output di Sunboard.
3. Pilih recording endpoint virtual sebagai microphone input pada Discord/game/meeting.
4. Uji suara dan volume.
5. Hindari feedback loop dengan tidak mengarahkan microphone monitoring kembali ke input yang sama tanpa memahami routing.

Jangan bundel driver pihak ketiga tanpa lisensi dan izin distribusi yang jelas.

---

## 11. Global Keyboard Hook dan Shortcut

### 11.1 Default numpad mapping

Default awal:

| Tombol | Aksi |
|---|---|
| NumPad 7 | Sound slot 1 |
| NumPad 8 | Sound slot 2 |
| NumPad 9 | Sound slot 3 |
| NumPad 4 | Sound slot 4 |
| NumPad 5 | Sound slot 5 |
| NumPad 6 | Sound slot 6 |
| NumPad 1 | Sound slot 7 |
| NumPad 2 | Sound slot 8 |
| NumPad 3 | Sound slot 9 |
| NumPad 0 | Stop All |
| Decimal | Mute/Unmute |
| Add | Master Volume Up |
| Subtract | Master Volume Down |
| Enter | Random Sound (opsional, configurable) |

Mapping slot tidak boleh mengasumsikan hanya ada sembilan sound. Pengguna dapat mengubah mapping dan menambah custom shortcut.

### 11.2 Custom shortcuts

- Pengguna dapat menekan kombinasi tombol pada dialog capture.
- Tampilkan kombinasi yang ditangkap.
- Validasi duplicate shortcut.
- Validasi shortcut konflik dengan Windows.
- Pengguna dapat menghapus atau menonaktifkan binding.
- Sediakan toggle global shortcuts enabled/disabled.

### 11.3 Keyboard hook implementation

- Gunakan `WH_KEYBOARD_LL` jika sesuai kebutuhan global hook.
- Simpan delegate agar tidak di-GC selama hook aktif.
- Gunakan `CallNextHookEx` untuk event yang tidak dimiliki Sunboard.
- Hook callback tidak boleh melakukan decode audio, disk I/O, atau operasi UI kompleks.
- Pastikan `UnhookWindowsHookEx` dipanggil saat shutdown.
- Tangani exception di callback agar tidak merusak proses.
- Jangan memblokir keypress umum.
- Bedakan numpad key dari number-row key.
- Uji perilaku NumLock aktif/nonaktif.
- Hindari mengonsumsi Ctrl+C, Alt+Tab, Win key, dan shortcut sistem penting.
- Sediakan mode pause shortcut untuk menghindari konflik saat mengetik atau menggunakan aplikasi tertentu.

### 11.4 Catatan teknis

Jangan menganggap `RegisterHotKey` selalu cukup untuk semua kebutuhan. Pilih mekanisme yang sesuai untuk numpad dan custom shortcut. Jika hook dipilih, dokumentasikan tradeoff dan pengujian. Jangan memasang hook dengan privilege lebih tinggi daripada yang dibutuhkan.

---

## 12. System Tray dan Startup

### 12.1 Tray

Menu tray:
- Open Sunboard.
- Stop All.
- Mute/Unmute.
- Enable/Disable Shortcuts.
- Exit.

Ketentuan:
- Minimize to tray.
- Close button dapat diatur untuk minimize to tray atau exit.
- Klik ikon tray membuka atau memulihkan window.
- Shutdown harus benar-benar menutup proses dan melepas seluruh resource.

### 12.2 Startup

- Optional, default disabled.
- Gunakan mekanisme per-user seperti Startup folder shortcut atau mekanisme transparan lain.
- Tidak membutuhkan administrator.
- Jangan mengubah Windows Task Scheduler atau registry secara tersembunyi.
- Jika registrasi gagal, tampilkan pesan dan tetap izinkan penggunaan aplikasi.
- Sediakan toggle untuk mengaktifkan/menonaktifkan startup.

---

## 13. Logging dan Error Handling

- Log lokal dengan ukuran terbatas/rolling.
- Jangan log isi file audio.
- Jangan mengirim log ke internet.
- Log error audio device, file missing, settings parse, dan shortcut initialization.
- Pesan UI harus ringkas dan actionable.
- Detail teknis disimpan di log.
- Hindari dialog error berulang untuk error yang sama.
- Tidak boleh ada unhandled exception pada alur normal.

---

## 14. Performa dan Kualitas

### 14.1 Prinsip optimasi

- Tidak ada polling tanpa kebutuhan.
- Tidak ada network calls saat runtime.
- Tidak ada browser runtime.
- Jangan load semua audio berukuran besar ke RAM tanpa batas.
- Jangan melakukan disk I/O pada keyboard hook callback.
- Gunakan disposal deterministik.
- Hindari binding/UI yang membuat seluruh grid dirender ulang saat satu tile berubah.
- Gunakan virtualization jika library menjadi sangat besar dan diperlukan.

### 14.2 Pengukuran

Ukur dan laporkan:
- Idle memory setelah startup.
- Idle CPU setelah aplikasi stabil.
- Waktu startup.
- Waktu dari trigger shortcut ke audio start.
- Jumlah voice yang diuji bersamaan.
- Perilaku ketika output device dicabut.

Angka target awal bersifat aspiratif, bukan klaim:
- Idle CPU mendekati 0% saat tidak ada aktivitas.
- RAM idle diupayakan di bawah 80 MB pada build Release, tergantung runtime, NAudio, dan perangkat.
- Respons trigger terasa instan pada library yang telah siap.
- Tidak ada pertumbuhan resource terus-menerus setelah playback berulang.

Laporkan hasil pengukuran aktual beserta kondisi pengujian. Jangan mengarang benchmark.

---

## 15. Security dan Privacy

- Aplikasi berjalan tanpa administrator untuk penggunaan normal.
- Tidak ada telemetry.
- Tidak ada koneksi jaringan.
- Jangan mengunduh atau mengeksekusi file dari sumber luar.
- Jangan mengubah Windows audio default device secara diam-diam.
- Jangan membuat startup persistence tanpa toggle yang jelas.
- Jangan menghapus file audio asli tanpa konfirmasi eksplisit.
- Validasi path dan file sebelum dibuka.
- Hindari memuat file dari path yang tidak valid.
- Jangan mengeksekusi perintah shell dari nama file atau metadata audio.

---

## 16. Testing Strategy

### 16.1 Unit tests

Prioritas:
- Settings serialization/deserialization.
- Settings default.
- Settings corrupted file recovery.
- Schema version migration.
- Sound library add/remove/rename.
- Duplicate file detection.
- Shortcut duplicate validation.
- Shortcut mapping serialization.
- Voice limit policy.

### 16.2 Manual tests

Audio:
- Import WAV, MP3, OGG.
- File rusak.
- File hilang setelah import.
- File dengan path panjang/spasi/karakter Unicode.
- Play, stop, Stop All.
- Multi-sound overlap.
- Rapid repeated trigger.
- Master/per-sound volume.
- Mute/unmute.

Keyboard:
- Numpad vs number row.
- NumLock on/off.
- Shortcut saat Sunboard foreground.
- Shortcut saat aplikasi lain foreground.
- Shortcut disabled.
- Konflik shortcut.
- Shutdown dan restart hook.

Device:
- Speaker only.
- Headset only.
- Virtual endpoint only.
- Both outputs.
- Device unplug/reconnect.
- Endpoint unavailable.

Tray/startup:
- Minimize to tray.
- Restore from tray.
- Stop All dari tray.
- Exit dari tray.
- Startup disabled/enabled.
- Close-to-tray behavior.

### 16.3 Regression

Setiap fase wajib:
- `dotnet restore`
- `dotnet build -c Release`
- `dotnet test -c Release` jika test project tersedia.
- Uji manual fitur utama yang terdampak.

---

## 17. Tahapan Implementasi dan Acceptance Criteria

Implementasi wajib dilakukan per fase. Jangan melewati acceptance criteria.

### Phase 0 — Repository inspection dan baseline

Tugas:
1. Baca plan.md dan README.
2. Periksa `.slnx`, `.csproj`, App.xaml, MainWindow.xaml, dan file template.
3. Verifikasi target framework `net10.0-windows` dan `UseWPF`.
4. Periksa SDK dengan `dotnet --info`.
5. Pastikan project dapat restore dan build.
6. Buat `.gitignore` untuk bin, obj, `.vs`, user-specific files, dan artifacts.
7. Catat struktur aktual.

Acceptance:
- `dotnet restore` sukses.
- `dotnet build -c Release` sukses.
- Tidak ada perubahan framework.
- Tidak ada file template terhapus tanpa alasan.

### Phase 1 — UI shell dan soundboard dasar

Tugas:
1. Terapkan dark theme.
2. Buat layout sidebar, header, master control strip, dan grid.
3. Buat SoundItem model dan SoundTileViewModel.
4. Implementasi import audio.
5. Tampilkan empty state dan sound tiles.
6. Implementasi click-to-play melalui default output.
7. Implementasi Stop All.
8. Implementasi master volume dan per-sound volume.
9. Implementasi JSON persistence untuk sound library dan setting dasar.
10. Tangani file missing dan unsupported format.

Acceptance:
- Aplikasi terbuka dengan UI konsisten.
- Pengguna dapat import minimal satu file yang didukung.
- Sound tile tampil.
- Tile dapat memutar audio.
- Volume dapat diubah.
- Stop All berfungsi.
- Setelah restart, library masih tersedia.
- Build Release sukses.

**Checkpoint review pengguna:** Setelah Phase 1, hentikan pekerjaan dan berikan ringkasan serta screenshot/hasil UI bila tersedia. Jangan lanjut ke Phase 2 sebelum disetujui.

### Phase 2 — Keyboard shortcuts

Tugas:
1. Implementasi KeyboardHookService.
2. Implementasi shortcut mapping.
3. Tambahkan default numpad mapping.
4. Tambahkan shortcut capture.
5. Tambahkan custom shortcut.
6. Tambahkan duplicate/conflict validation.
7. Tambahkan enable/disable global shortcuts.
8. Uji NumLock dan number-row distinction.

Acceptance:
- Shortcut memicu sound saat aplikasi tidak fokus.
- Number row tidak tertukar dengan numpad.
- Pengetikan normal tidak terganggu.
- Hook dilepas saat exit.
- Tidak ada operasi berat di callback.

### Phase 3 — Multi-sound dan audio hardening

Tugas:
1. Multi-instance playback.
2. Voice limit.
3. Stop per sound.
4. Stop All.
5. Rapid trigger handling.
6. Bounded cache/preload jika diperlukan.
7. Cleanup semua audio resource.
8. Recovery dari file/device error.

Acceptance:
- Beberapa suara overlap.
- Voice limit dipatuhi.
- Tidak ada UI freeze.
- Tidak ada resource leak yang terlihat setelah stress test.
- Error tidak menyebabkan crash.

### Phase 4 — Device selection dan dual output

Tugas:
1. Enumerasi audio output endpoints.
2. UI pilihan Main Output.
3. UI pilihan Secondary Output.
4. Routing Main Only, Secondary Only, Both.
5. Fallback saat salah satu device gagal.
6. Simpan pilihan device.
7. Dokumentasikan setup virtual cable.

Acceptance:
- Main Only berfungsi.
- Secondary Only berfungsi.
- Both mengirim suara ke dua endpoint.
- Device yang tidak tersedia menghasilkan warning.
- Kegagalan satu endpoint tidak membuat aplikasi crash.
- Tidak ada perubahan Windows default device secara diam-diam.

### Phase 5 — System tray dan startup

Tugas:
1. Tambahkan tray icon.
2. Menu tray.
3. Minimize to tray.
4. Close behavior settings.
5. Startup toggle.
6. Per-user startup integration.
7. Shutdown cleanup.

Acceptance:
- Aplikasi dapat berjalan di tray.
- Dapat dipulihkan dari tray.
- Stop All dan Mute dapat diakses dari tray.
- Startup hanya aktif jika pengguna mengaktifkan.
- Exit benar-benar menghentikan proses dan hook.

### Phase 6 — Library management dan UX refinement

Tugas:
1. Search/filter.
2. Categories.
3. Rename.
4. Tile color.
5. Shortcut edit dari tile.
6. Relink missing files.
7. Optional copy-to-library.
8. Improve keyboard navigation dan accessibility.

Acceptance:
- Pengelolaan sound tidak merusak file asli.
- Search/filter akurat.
- Settings tetap tersimpan setelah restart.
- UI tetap responsif dengan library besar.

### Phase 7 — Release, packaging, dan final verification

Tugas:
1. Release build.
2. Test suite.
3. Publish self-contained x64 single file.
4. Uji di Windows 10/11.
5. Uji di environment tanpa .NET runtime jika memungkinkan.
6. Ukur resource.
7. Buat README pengguna.
8. Dokumentasikan shortcut default.
9. Dokumentasikan virtual cable.
10. Dokumentasikan lokasi settings/log/library.
11. Catat known limitations.

Perintah publish:

```powershell
dotnet publish .\Sunboard\Sunboard.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true
```

Acceptance:
- Publish sukses.
- EXE berjalan.
- Fitur utama telah diuji.
- Tidak ada klaim fitur yang belum diverifikasi.
- README mencerminkan perilaku aplikasi aktual.

---

## 18. Perintah Verifikasi Harian

Jalankan dari root repository:

```powershell
dotnet --info
dotnet restore .\Sunboard.slnx
dotnet build .\Sunboard.slnx -c Release
dotnet test .\Sunboard.slnx -c Release
```

Untuk menjalankan aplikasi:

```powershell
dotnet run --project .\Sunboard\Sunboard.csproj
```

Jika shell yang digunakan Git Bash, path command dapat ditulis dengan slash `/` atau format path yang diterima dotnet CLI.

---

## 19. Aturan Kerja untuk Antigravity Agent

1. **Baca seluruh plan.md terlebih dahulu.**
2. Periksa repository aktual sebelum mengubah file.
3. Jangan mengasumsikan file/folder yang disebut plan sudah ada.
4. Jangan membuat ulang solution atau project yang sudah berhasil dibuat.
5. Jangan mengganti `.slnx` menjadi `.sln` tanpa kebutuhan nyata.
6. Jangan mengubah target framework dari .NET 10.
7. Jangan mengganti WPF dengan framework lain.
8. Implementasikan hanya fase yang sedang diminta.
9. Jangan melanjutkan melewati checkpoint review.
10. Setelah setiap fase, build dan test.
11. Perbaiki error yang disebabkan perubahan sendiri sebelum melaporkan selesai.
12. Jangan menyatakan fitur selesai jika belum diimplementasikan dan diverifikasi.
13. Jika requirement tidak dapat dipenuhi dengan API/package yang dipilih, jelaskan kendala dan opsi terkecil sebelum mengubah desain.
14. Jangan menambah dependency besar untuk masalah kecil.
15. Pertahankan kode sederhana, terpisah, dan dapat diuji.
16. Gunakan nama produk, namespace, assembly, folder, dan branding **Sunboard** secara konsisten.
17. Jangan menyisakan nama Cipi Soundboard atau nama project sebelumnya.
18. Jangan menulis placeholder seolah-olah fitur sudah berfungsi.
19. Jangan melakukan refactor luas yang tidak diperlukan untuk fase aktif.
20. Pada akhir fase, laporkan:
    - Ringkasan perubahan.
    - Daftar file baru/diubah.
    - Dependency baru dan alasannya.
    - Perintah build/test yang dijalankan.
    - Hasil aktual.
    - Langkah pengujian manual.
    - Known issues.
    - Fase berikutnya yang menunggu persetujuan.

---

## 20. Prompt Awal untuk Antigravity

Gunakan instruksi berikut setelah membuka folder repository Sunboard:

> Baca seluruh `plan.md` dan `README.md`. Periksa struktur repository aktual dan kondisi project WPF yang sudah dibuat. Project menggunakan .NET 10 WPF dan solution `Sunboard.slnx`; jangan membuat ulang project.
>
> Mulai **Phase 0 dan Phase 1 saja** dari plan.md. Implementasikan UI shell dark theme dan vertical-slice soundboard yang benar-benar dapat digunakan: import file audio yang didukung, menampilkan tile, click-to-play melalui default Windows output, Stop All, master volume, per-sound volume, serta persistensi JSON.
>
> Ikuti struktur dan prinsip arsitektur dalam plan. Jangan implementasikan global keyboard hook, custom shortcuts, dual output, virtual cable routing, system tray, atau startup pada tahap ini.
>
> Setelah implementasi, jalankan restore, Release build, dan test yang tersedia. Perbaiki error. Laporkan file yang berubah, dependency, hasil build/test, cara menjalankan, dan keterbatasan yang belum selesai. Berhenti setelah Phase 1 untuk menunggu review saya.

---

## 21. Definition of Done

Sunboard dianggap siap rilis hanya jika:

- [ ] Native WPF .NET 10, bukan web wrapper.
- [ ] Build Release berhasil.
- [ ] Sound library dapat dikelola.
- [ ] Audio playback stabil.
- [ ] Global shortcuts berfungsi tanpa mengganggu input lain.
- [ ] Numpad dibedakan dari number row.
- [ ] Multi-sound berjalan.
- [ ] Master dan per-sound volume berfungsi.
- [ ] Dual output diuji dengan perangkat nyata.
- [ ] Virtual cable routing didokumentasikan.
- [ ] System tray berfungsi.
- [ ] Startup bersifat opt-in.
- [ ] Settings tahan terhadap file rusak/missing.
- [ ] Audio resources dibersihkan dengan benar.
- [ ] Tidak ada network calls atau telemetry.
- [ ] Portable/self-contained EXE berhasil dijalankan.
- [ ] README dan known limitations lengkap.

**Prioritas tertinggi:** stabilitas audio, ketepatan shortcut, dan penggunaan resource yang rendah. Fitur visual tambahan tidak boleh mengorbankan tiga prioritas tersebut.
