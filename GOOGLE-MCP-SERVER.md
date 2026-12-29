# Google MCP Aggregator — Penjelasan Server

Server all-in-one Google Workspace MCP yang sudah jadi dan online.

- Base URL: `https://google-mcp.botsec.dev`
- Endpoint MCP: `https://google-mcp.botsec.dev/mcp`
- Health: `GET https://google-mcp.botsec.dev/api/health`
- Versi: 1.3.0, endpoint-only. Tidak ada dashboard web di server; akun
  email+password dibuat dan dipakai dari aplikasi portable.

## Cara kerjanya

Google menyediakan server MCP resmi terpisah per produk, masing-masing
dengan URL sendiri: Drive, Gmail, Docs, Sheets, Slides, Calendar, Chat,
Tasks, dan People. Server ini adalah aggregator di tengah: client AI cukup
connect ke satu endpoint `https://google-mcp.botsec.dev/mcp`, dan server
meneruskan tiap panggilan tool ke server Google yang tepat.

Tool dari semua produk yang diaktifkan user digabung dalam satu daftar dan
diberi namespace produk agar tidak tabrakan nama: `drive_*`, `gmail_*`,
`docs_*`, `sheets_*`, `slides_*`, `calendar_*`, `chat_*`, `tasks_*`,
`people_*`. Access token Google user di-refresh otomatis oleh server saat
kedaluwarsa. Respons upstream Google dalam format JSON maupun SSE
(Streamable HTTP) sama-sama ditangani.

Server berjalan 24 jam di VPS dengan restart otomatis. Online-nya mengikuti
server, bukan aplikasi portable: setelah user selesai setup, endpoint MCP
tetap hidup walaupun aplikasi portable ditutup dan PC user mati.

## BYO OAuth

Setiap user memakai Google OAuth client ID + secret dari Google Cloud
project mereka sendiri. Bukan client milik operator server. Kuota Google
(5.000 request per hari per produk di tier gratis), kredensial, dan consent
adalah milik user masing-masing.

Aplikasi portable adalah antarmuka setup-nya: tempat user memasukkan
client ID + secret mereka, memilih produk, dan melakukan Connect Google
lewat OAuth loopback lokal. Hasilnya dikirim ke server lewat API JSON di
bawah ini. Client secret dan token Google tersimpan terenkripsi
AES-256-GCM di server dan tidak pernah dikembalikan oleh API.

## API server

Akun di server ini adalah email + password, dibuat dan dipakai dari
aplikasi portable. **Login adalah jalur pemulihan catatan:** bila aplikasi
portable terpasang ulang atau user ganti PC, cukup login untuk mendapat API
key baru yang terikat pada catatan yang sama, sehingga kredensial dan token
Google yang sudah tersimpan bisa dipakai lagi dan tidak menjadi orphan.
Key lama langsung tidak berlaku setiap login dan rotate. Satu API key aktif
per akun.

Format API key: `gmcp_` diikuti tepat 43 karakter base64url dari 32 byte
acak — total 48 karakter, pola `^gmcp_[A-Za-z0-9_-]{43}$`. Register, login,
dan rotate menerbitkan key dengan format ini; server hanya menyimpan hash
SHA-256-nya, dan key hanya tampil sekali saat diterbitkan. Semua body JSON,
dan semua endpoint provisioning serta MCP memakai header
`Authorization: Bearer <api_key>`. Key yang tidak dikenal mengembalikan
`401` di semua endpoint — catatan hanya lahir dari register, tidak pernah
dibuat otomatis dari key baru.

### Register dan login

```http
POST /api/register
{"email":"user@example.com","password":"minimal-8-karakter"}
```

Membuat akun dan mengembalikan `201` berisi `api_key` (tampil sekali) dan
`mcp_url`. Email yang sudah terdaftar mengembalikan `409` — user diminta
login agar catatan lamanya pulih, bukan membuat catatan baru. Password
tersimpan sebagai hash scrypt.

```http
POST /api/login
{"email":"user@example.com","password":"minimal-8-karakter"}
```

Mengembalikan `api_key` baru untuk akun dan catatan yang sama; key lama
langsung tidak berlaku dan kredensial Google tersimpan tidak berubah.
Email atau password salah mengembalikan `401`.

### Kredensial Google user

```http
PUT /api/credentials
Authorization: Bearer <api_key>

{
  "client_id": "1234567890-contoh.apps.googleusercontent.com",
  "client_secret": "secret-milik-user",
  "products": ["drive", "gmail", "calendar"]
}
```

ID produk yang valid: `drive`, `gmail`, `docs`, `sheets`, `slides`,
`calendar`, `chat`, `tasks`, `people`. Mengganti client ID atau pilihan
produk menghapus token Google yang tersimpan dan mengembalikan
`"reconnect_required": true`, artinya user harus Connect Google lagi.
Pada pembaruan dengan client ID yang sama, `client_secret` boleh
dikosongkan untuk mempertahankan secret tersimpan.

### Token hasil Connect Google

Connect Google dijalankan lokal oleh aplikasi portable:

1. User mengaktifkan API tiap produk terpilih beserta layanan MCP
   `*mcp.googleapis.com` yang bersesuaian di Google Cloud project-nya,
   lalu membuat OAuth client dengan opsi **Use this client for an
   AI-powered agent** dicentang.
2. Redirect URI yang didaftarkan adalah loopback aplikasi portable,
   contoh `http://127.0.0.1:8765/callback`.
3. Aplikasi membuka endpoint otorisasi Google dengan
   `response_type=code`, `access_type=offline`, `prompt=consent`, PKCE
   (`code_challenge_method=S256`), `state` acak, redirect URI loopback,
   dan gabungan scope produk terpilih.
4. Code ditukar di `https://oauth2.googleapis.com/token` memakai client
   ID, client secret, redirect URI, dan PKCE verifier yang sama.
5. Token hasil tukar dikirim ke server:

```http
PUT /api/tokens
Authorization: Bearer <api_key>

{
  "refresh_token": "google-refresh-token",
  "access_token": "google-access-token",
  "expires_at": 1767225600,
  "scopes": ["https://www.googleapis.com/auth/drive.readonly"]
}
```

`refresh_token` wajib; `access_token`, `expires_at`, dan `scopes`
opsional. `expires_at` menerima epoch detik, epoch milidetik, atau string
tanggal ISO.

### Status, hapus, rotate

```http
GET    /api/status         (Bearer)
DELETE /api/credentials    (Bearer)
POST   /api/apikey/rotate  (Bearer, body {})
```

Status berisi email akun, MCP URL, apakah kredensial sudah terisi, client
ID, status koneksi, kedaluwarsa token, scope yang diberikan, dan tiap
produk dengan flag `selected`/`connected` beserta scope-nya. Tidak pernah
berisi client secret atau token.

Delete menghapus client secret dan token Google tersimpan; akun dan API
key tetap ada sehingga portable bisa provisioning lagi dengan key yang
sama. Rotate mengembalikan API key baru sekali tampil dengan format yang
sama untuk akun yang sama, dan key lama langsung tidak berlaku.

### Endpoint MCP

```http
POST /mcp
Authorization: Bearer <api_key>
Content-Type: application/json

{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26"}}
```

Method yang didukung: `initialize`, `notifications/initialized`, `ping`,
`tools/list`, `tools/call`. `GET /` mengembalikan JSON informasi service,
daftar endpoint, dan 9 produk. `GET /api/health` mengembalikan status dan
versi. Tidak ada halaman HTML di server ini.

## Scope OAuth per produk

Aplikasi portable meminta gabungan scope dari produk yang dipilih user.
Prefix lengkap tiap scope adalah `https://www.googleapis.com/`.

| ID | Produk | Scope |
| --- | --- | --- |
| drive | Google Drive | `auth/drive.readonly`, `auth/drive.file` |
| gmail | Gmail | `auth/gmail.readonly`, `auth/gmail.compose` |
| docs | Google Docs | `auth/drive.readonly`, `auth/drive.file`, `auth/documents.readonly`, `auth/documents` |
| sheets | Google Sheets | `auth/drive.readonly`, `auth/drive.file`, `auth/spreadsheets.readonly`, `auth/spreadsheets` |
| slides | Google Slides | `auth/drive.readonly`, `auth/drive.file`, `auth/presentations.readonly`, `auth/presentations` |
| calendar | Google Calendar | `auth/calendar.calendarlist.readonly`, `auth/calendar.events.freebusy`, `auth/calendar.events.readonly` |
| chat | Google Chat | `auth/chat.spaces.readonly`, `auth/chat.memberships.readonly`, `auth/chat.messages.readonly`, `auth/chat.messages.create`, `auth/chat.users.readstate.readonly` |
| tasks | Google Tasks | `auth/tasks.readonly`, `auth/tasks` |
| people | People | `auth/directory.readonly`, `auth/userinfo.profile`, `auth/contacts.readonly` |

## Keamanan server

- Client secret dan refresh/access token terenkripsi AES-256-GCM saat
  disimpan; secret tidak pernah dikembalikan API atau ditulis ke log.
- Password akun memakai hash scrypt. Tidak ada session browser atau
  cookie; login ada agar portable yang terpasang ulang bisa memulihkan
  catatan yang sama, bukan membuatnya orphan.
- API key tampil sekali saat register, login, atau rotate, dan hanya hash
  SHA-256-nya yang disimpan. Login dan rotate langsung membatalkan key lama.
- Rate limit pada register, login, provisioning, dan MCP; security
  headers; isolasi antar akun; timeout ke upstream Google.

## Batasan yang diketahui

- Aksi sensitif Google, misalnya kirim email, bisa meminta approval
  interaktif (MCP form elicitation) dari endpoint resmi Google. Server ini
  proxy headless dan belum bisa menampilkan form itu; permintaan approval
  diteruskan ke client sebagai error JSON-RPC yang jelas berisi payload
  elicitation, bukan ditelan diam-diam. Tool baca tidak terpengaruh.
- Satu proses; rate limit dan cache daftar tool (TTL 5 menit) di memori.
- Server tidak bisa memastikan token yang dikirim aplikasi portable
  benar-benar diterbitkan untuk client yang disimpan, sampai Google
  menerima refresh atau panggilan tool pertama.
- Server belum diuji terhadap Google asli dengan kredensial user sungguhan;
  alurnya terverifikasi terhadap mock upstream dan endpoint publiknya hidup.
