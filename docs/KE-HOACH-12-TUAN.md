# Kế hoạch triển khai Smart Fitness — 12 tuần, CI/CD & Chia nhánh chuẩn Git Convention (v1.0)

> **Trạng thái: CHỜ DUYỆT (v1.0 — Đã tái cân đối khối lượng & bổ sung CI/Git Convention)**
> Tài liệu này được cập nhật cục bộ để duyệt trước khi thực thi. **Chưa tạo CI workflow, chưa push `develop`, chưa tạo nhánh/PR trên GitHub.**
>
> **Căn cứ:** SRS v1.1 (18/12/2026) — 39 REQ (`REQ-01..39`), 38 BR (`BR-01..38`), 7 TBD (`TBD-01..07`), 4 State Machines (`Invoice`, `Subscription HV/PT`, `PT Booking` 11 trạng thái, `Gym Equipment` 4 trạng thái).
>
> **Thông số dự án đã chốt:**
> - **Mục tiêu:** Đồ án MVP dữ liệu giả lập (0 đồng — Gemini API Key Pool, VNPay Sandbox, MinIO/Local Storage, Mailtrap/Console OTP; cấm gửi PII/dữ liệu thật sang AI bên thứ ba).
> - **Nhân sự & Thời gian:** 1 Full-stack · **12 tuần / 6 Sprint × 2 tuần = 60 ngày công** (**56 ngày sản xuất P0 + 4 ngày buffer**, đã xử lý triệt để lỗi vượt tải 93 ngày của bản v0.1).
> - **Môi trường demo:** Docker Compose cục bộ + **Cloudflare Tunnel / ngrok** cấp HTTPS thật (test cài PWA điện thoại, Camera QR, Web Push, nhận VNPay IPN thật).
> - **UI System:** Vue 3 + TypeScript + Vite + **Tailwind CSS v4 + shadcn-vue (Reka UI) + Lucide Icons**.
> - **Git & CI:** Nhánh `develop` trên `origin`; mọi PR (`feat/ci/chore/docs/fix`) **Squash Merge vào `develop`** (chỉ release mới merge vào `main`); GitHub Actions CI cân bằng gồm **Client + Server + AI Service + PR Title Convention Check**.

---

## 0. Hiện trạng repo cần xử lý ngay ở M0

| Hạng mục | Hiện trạng thực tế trong repo | Hành động kế hoạch |
|---|---|---|
| Backend (`backend/`) | `SmartFitness.slnx` (.NET 10.0.401: `Api`, `Core`, `Infra`), đã có Npgsql/Redis/BCrypt/JWT/Scalar nhưng `Program.cs` còn mẫu WeatherForecast, các thư mục nghiệp vụ rỗng, chưa có `SmartFitness.Tests` | M0 tạo `SmartFitness.Tests` khung để CI `dotnet test` chạy ngay; dựng `DbContext`, pipeline, middleware RBAC/Gating |
| Frontend (`frontend/`) | Vue 3.5 + Vite 8 + TS 6 (Node 22), chỉ mới có `vue`, chưa có router/pinia/tailwind/shadcn-vue/pwa/signalr/idb | M0 cài đầy đủ bộ UI + PWA + adapter `src/platform/` |
| AI Service (`ai-service/`) | FastAPI chỉ có `GET /health`; `requirements.txt` có LightGBM/SHAP/python-docx/pypdf; local dùng Python 3.15 | CI dùng **Python 3.12** trên `ubuntu-latest` để có wheel sẵn (tránh build native timeout), bổ sung `tests/test_health.py` |
| Hạ tầng (`docker-compose.yml`) | **Bị lỗi cú pháp**: nội dung đang là script PowerShell (`@' ... Set-Content`) lẫn đoạn README | Branch `#2` (`chore/m0-docker-compose-env`) viết lại YAML chuẩn (Postgres 16 + Redis 7 + MinIO) và tách `.env.example` |
| Git & CI | `origin` hiện chỉ có `main` (`8f39e79`), chưa push `develop`, chưa có `.github/workflows/`; `README.md` đang sửa cục bộ | Sau khi duyệt: push `develop` → mở PR `#0` (kế hoạch) & PR `#1` (CI 4 workflow) → squash merge vào `develop` |

---

## 1. Kiến trúc tổng thể, Tech Stack & Kiến trúc CI/CD

### 1.1 Kiến trúc 3 tầng (1 cơ sở phòng tập)

```
┌──────────────── Frontend Web/PWA hợp nhất (1 codebase Vue 3) ────────────────┐
│  Admin (Desktop) │ Staff (Desktop + Webcam ≥720p) │ PT (PWA) │ Member (PWA)  │
│  Tự phân luồng sau login · Tailwind v4 + shadcn-vue + Workbox SW + IndexedDB │
└──────────────┬───────────────────────────────────────────┬───────────────────┘
        REST JSON (HTTPS / TLS 1.2+)                 SignalR / WSS (Chat, Thông báo)
┌──────────────▼───────────────────────────────────────────────────────────────┐
│ Backend Core (.NET 10 LTS) — Nơi duy nhất thực thi luật nghiệp vụ nhạy cảm    │
│  • RBAC 4 vai trò + Service Gating middleware theo trạng thái gói (BR-36)    │
│  • Backend Proxy AI/OCR: giữ Gemini Key Pool, loại PII, tiền lọc + hậu kiểm  │
│  • VNPay v2.1.0: ký HMAC-SHA512, IPN quyết định kích hoạt (Return chỉ hiện)  │
│  • Hangfire Cron/Queue (lưu Postgres) · Audit `event_logs` · Chuẩn lỗi VN    │
└────┬──────────────┬───────────────┬──────────────────┬───────────────────────┘
     │              │               │                  │
 PostgreSQL 16   Redis 7         MinIO (dev)       ai-service (FastAPI nội bộ)
 (EF Core 10)    (QR single-use, / S3 (sau)        X-Internal-Key bắt buộc
                  cache, lock)                     /extract · /ai/* · /churn
```

**Chiến lược tách lớp sẵn sàng Capacitor (Android/iOS):** Toàn bộ API trình duyệt (`getUserMedia`, Screen Wake Lock, Vibration, Web Audio, Web Push VAPID, IndexedDB) được bọc trong `frontend/src/platform/` theo interface thuần. Khi đóng gói Capacitor sau này, chỉ thay implementation trong `platform/` bằng Capacitor plugin, không sửa code nghiệp vụ ở `modules/`.

**Chiến lược tách lớp Tích hợp ngoài (0 đồng → Thương mại):**
- **AI Provider (`IAiGateway`):** Chế độ Đồ án dùng **Gemini API Shared Key Pool** (mã hóa AES-256 trong DB/env, Round-Robin + failover 429/503) với dữ liệu giả lập 100%, **không gửi PII**. Khi thương mại hóa, chỉ đổi cấu hình provider sang endpoint có DPA + Zero Data Retention.
- **Thanh toán (`IPaymentGateway`):** Tách riêng adapter VNPay Sandbox (`vnp_TmnCode`, `vnp_HashSecret` chỉ ở backend). Demo qua Cloudflare Tunnel/ngrok để VNPay Sandbox gọi được IPN thật.
- **Storage (`IFileStorage`):** Adapter MinIO S3-compatible cục bộ (Docker), sẵn sàng trỏ Cloudflare R2/AWS S3 không đổi code nghiệp vụ.
- **Email/OTP (`IEmailSender`):** Dev/Demo dùng Mailtrap hoặc ghi OTP ra log server (kèm màn dev-inbox nội bộ nếu cần), tách interface sẵn sàng chuyển Resend/SMTP.

### 1.2 Tech Stack đã chốt

| Tầng | Stack chính thức | Ghi chú & lý do |
|---|---|---|
| **Frontend / PWA** | Vue 3.5, TypeScript, Vite 8, `vue-router`, `pinia`, **Tailwind CSS v4** (`@tailwindcss/vite`), **shadcn-vue** (Reka UI) + `lucide-vue-next`, `vite-plugin-pwa` (Workbox), `@microsoft/signalr`, `idb` | 1 codebase hợp nhất 4 role; shadcn-vue tối ưu bundle cho FCP `< 2,5s` và nút bấm mobile `≥ 48×48 dp` |
| **Backend Core** | ASP.NET Core 10 LTS, EF Core 10 + Npgsql (PostgreSQL 16), StackExchange.Redis (Redis 7), SignalR, JWT Bearer + BCrypt, **Hangfire.PostgreSql**, MinIO SDK / AWSSDK.S3, ClosedXML (xuất `.xlsx`), WebPush (VAPID), xUnit | Giữ đúng scaffold sẵn có; Hangfire quản lý cron bền vững; SignalR đáp ứng chat `< 500ms` |
| **AI / ML Service** | Python FastAPI, `python-docx`, `pypdf`, `google-genai` (hoặc httpx REST gọi Gemini qua Proxy), `lightgbm` + `shap` (chỉ bật khi đạt gate TBD-05), `pytest` | Chỉ giao tiếp nội bộ qua `X-Internal-Key`, không mở thẳng ra internet |
| **Hạ tầng & Demo** | Docker Compose (`postgres:16-alpine`, `redis:7-alpine`, `cgr.dev/chainguard/minio:latest`), Cloudflare Tunnel / ngrok (HTTPS public cho PWA + Camera + VNPay IPN) | Chi phí 0 đồng, tái lập môi trường bằng 1 lệnh |
| **Khuôn mặt (P1)** | On-device (`@vladmandic/face-api` / MediaPipe FaceLandmarker) + liveness EAR; chỉ gửi vector mã hóa AES-256-GCM lên backend | Tách sang Phase mở rộng P1 để đảm bảo đường găng 12 tuần |

### 1.3 Cấu trúc thư mục Monorepo

```
.github/
  workflows/
    ci-client.yml          # Frontend: npm ci, vue-tsc, vite build (+ test/lint sau M0)
    ci-server.yml          # Backend: dotnet restore, build Release, dotnet test
    ci-ai-service.yml      # AI Service: Python 3.12, compileall, pytest
    pr-title.yml           # Bắt buộc PR Title theo Conventional Commits
backend/
  SmartFitness.slnx
  SmartFitness.Core/       # Entities, Enums (State Machines), DTOs, Domain Rules thuần
  SmartFitness.Infra/      # Persistence (DbContext, Migrations), Services, External (VNPay, Gemini, MinIO, Mail), Jobs
  SmartFitness.Api/        # Controllers (theo M1..M8), Hubs (SignalR), Middlewares (RBAC, Gating, Error VN)
  SmartFitness.Tests/      # Unit & Integration tests (xUnit) cho Rules, Gating, Booking Lock, VNPay IPN
frontend/
  src/
    platform/              # Adapter Web APIs (camera, wakeLock, vibration, audio, push, idb) — sẵn Capacitor
    components/ui/         # shadcn-vue components
    layouts/               # AdminLayout, StaffLayout, PtLayout, MemberLayout (bottom-nav 5 mục)
    stores/                # auth, subscription, notification, offlineWorkout
    services/              # axios/fetch client (refresh token, lỗi VN), signalr client
    modules/               # m1-auth .. m8-admin
ai-service/
  app/                     # main.py, extract.py, roadmap.py, chat_rag.py, churn.py
  tests/                   # test_health.py, test_extract.py, test_rag.py
docs/
  KE-HOACH-12-TUAN.md      # File kế hoạch này
docker-compose.yml         # Postgres 16 + Redis 7 + MinIO
```

### 1.4 Thiết kế GitHub Actions CI Workflows (Branch `#1`: `ci/setup-github-workflows`)

Thiết kế theo mức **Cân bằng** đã chốt — chạy nhanh, không làm nghẽn PR giai đoạn đầu nhưng chặn ngay lỗi biên dịch, lỗi type, lỗi test và sai chuẩn tiêu đề PR:

| File workflow | Trigger & Path filter | Các bước kiểm tra | Lưu ý kỹ thuật tránh bẫy CI |
|---|---|---|---|
| `ci-client.yml` | `pull_request`, `push` (`develop`, `main`) · paths: `frontend/**`, workflow file | Node 22 + cache npm → `npm ci` → `npx vue-tsc -b` → `npm run build` (M0+ thêm `npm run test:unit` nếu cấu hình Vitest) | Dùng `working-directory: frontend`; có `concurrency` hủy run cũ cùng nhánh để tiết kiệm phút CI |
| `ci-server.yml` | `pull_request`, `push` (`develop`, `main`) · paths: `backend/**`, workflow file | .NET 10.0.x + cache NuGet → `dotnet restore` → `dotnet build -c Release --no-restore` → `dotnet test -c Release --no-build` | Tạo sẵn `SmartFitness.Tests` khung (1 test smoke) ở M0 để `dotnet test` luôn trả exit 0 sạch sẽ |
| `ci-ai-service.yml` | `pull_request`, `push` (`develop`, `main`) · paths: `ai-service/**`, workflow file | Python **3.12** + cache pip → cài `requirements-ci.txt` (hoặc `requirements.txt` + `pytest`) → `python -m compileall app` → `pytest` | Không dùng Python 3.15 trên GitHub runner vì `lightgbm`/`shap` chưa có wheel ổn định trên Linux; thêm `tests/test_health.py` gọi `TestClient(app).get("/health")` |
| `pr-title.yml` | `pull_request_target` (`opened`, `edited`, `synchronize`, `reopened`) trên mọi PR vào `develop`, `main` | `amannn/action-semantic-pull-request@v5` kiểm tra định dạng `<type>(<scope>): <subject>` | Cho phép types: `feat`, `fix`, `docs`, `chore`, `ci`, `refactor`, `test`, `perf`, `style`, `build`, `revert`. Không gắn path filter nên chạy cho 100% PR |

> **Xử lý bẫy Branch Protection với `paths:`:** Nếu bật "Require status checks" trên GitHub cho `ci-client`/`ci-server`/`ci-ai-service` mà có `paths:`, PR chỉ sửa `docs/` sẽ bị treo ở trạng thái *Expected*. Có 2 cách an toàn: (1) Dùng `dorny/paths-filter@v3` để job luôn chạy và tự skip bước build nếu không đổi thư mục (khuyên dùng cho Branch Protection), hoặc (2) Chỉ bắt buộc `pr-title` làm required check chung và để 3 CI build chạy theo `paths:`. Branch `#1` sẽ áp dụng cách **(1)** cho 3 workflow để **mọi PR đều có trạng thái xanh rõ ràng** trước khi Squash Merge.

### 1.5 Quy ước dùng chung & Tuân thủ pháp lý 2026

- **Bản địa hóa 100% tiếng Việt:** Múi giờ duy nhất `Asia/Ho_Chi_Minh` (`UTC+07:00`), định dạng `DD/MM/YYYY`, `HH:mm` (24h), `VNĐ`, `kg`, `cm` qua 1 helper dùng chung ở M0.
- **Chuẩn lỗi & Audit Log:** Mọi API lỗi trả `{ code, message, traceId }` bằng tiếng Việt, không lộ stack trace. `event_logs` lọc bỏ tuyệt đối: mật khẩu, JWT/refresh token, API key, thông tin thẻ, ảnh/vector khuôn mặt.
- **Pháp lý Việt Nam (Luật 91/2025/QH15, NĐ 356/2025, Luật AI 134/2025/QH15, NĐ 142/2026):**
  - Dữ liệu sức khỏe/chấn thương và sinh trắc học là dữ liệu nhạy cảm: **cấm gửi PII** (họ tên, SĐT, email, mã HV, giao dịch tài chính) sang AI bên thứ ba; không tuyên bố "ẩn danh hoàn toàn" khi còn chỉ số thể trạng/chấn thương.
  - Gắn cố định miễn trừ trách nhiệm y khoa, nhãn nhận biết nội dung do AI tạo và nút chuyển sang PT/nhân viên ở mọi màn AI.
  - Chế độ đồ án chỉ dùng 100% dữ liệu giả lập (`*@seed.local`).

---

## 2. Sơ đồ phụ thuộc, Lộ trình 6 Sprint cân đối & Quy trình Git Convention

### 2.1 Sơ đồ phụ thuộc & Đường găng (Critical Path)

```mermaid
flowchart LR
  M0["M0 Nền tảng & CI"] --> M1["M1 Auth/RBAC/Hồ sơ"]
  M1 --> M2["M2 Gói/VNPay/Bảo lưu"]
  M1 --> M3["M3 Check-in QR động"]
  M2 --> M3
  M1 --> M4["M4 Lịch PT 120p/Lương"]
  M2 --> M4
  M1 --> M5["M5 Thiết bị/Bài tập/QR"]
  M5 --> M6["M6 Giáo án/Tập Offline"]
  M4 --> M6
  M1 --> M7["M7 Dinh dưỡng/AI/RAG/Chat"]
  M5 --> M7
  M2 -. Service Gating BR-36 .-> M7
  M3 --> M8["M8 Thông báo/Cron/KPI"]
  M4 --> M8
  M6 --> M8
  M7 --> M8
  M2 --> M8
```

- **Đường găng (Critical Path):** `M0 → M1 → M2 → M4 → M6 → M7 → M8 → UAT`.
- **Chiến lược tuần tự hóa cho 1 Full-stack:** Không mở nhiều branch song song. Hoàn tất M3 trước M4 để có dữ liệu check-in thật; hoàn tất M5 + Seed lõi trước M6 và M7 để bộ tiền lọc thiết bị/chấn thương có dữ liệu chuẩn ngay khi viết AI.

### 2.2 Lộ trình 6 Sprint × 2 tuần (56 ngày công P0 + 4 ngày buffer = 60 ngày)

| Sprint | Tuần | Module & Branch | Ngày công (+Buffer) | Mốc Demo kiểm chứng cuối Sprint |
|---|---|---|---|---|
| **Sprint 1** | 1–2 | Docs `#0`, M0 (`#1`–`#4`), M1 Auth (`#5`) | **9,5d** (+0,5d) | CI 4 workflow xanh; `docker compose up` + Tunnel HTTPS chạy; cài được PWA trên điện thoại; đăng ký/đăng nhập/khóa TK, phân luồng đủ 4 vai trò |
| **Sprint 2** | 3–4 | M1 Hồ sơ (`#6`), M2 trọn bộ (`#7`–`#9`) | **9,5d** (+0,5d) | Mua gói qua VNPay Sandbox (IPN thật qua Tunnel) & tiền mặt; gửi lặp IPN không cộng trùng ngày; bảo lưu/đổi PT chuẩn Service Gating BR-36 |
| **Sprint 3** | 5–6 | M3 QR động (`#10`), M4 trọn bộ (`#11`–`#13`) | **9,5d** (+0,5d) | Quét QR động `< 1,5s` màn Staff xanh/đỏ; đặt lịch PT 120p chống race condition; test đủ 4 nhánh hủy/vắng/xác nhận 2 chiều; bảng lương PT chốt kỳ + vi phạm |
| **Sprint 4** | 7–8 | M5 trọn bộ + Seed (`#14`–`#15`), M6 trọn bộ (`#16`–`#17`) | **9,5d** (+0,5d) | Quét QR máy hiện bài + cảnh báo đỏ chấn thương; PT import `.docx` ra JSON duyệt lưu; tập offline ghi 3 hiệp vào IndexedDB → online đồng bộ không trùng |
| **Sprint 5** | 9–10 | M7 trọn bộ (`#18`–`#21`) | **9,5d** (+0,5d) | Định mức dinh dưỡng 9 nguồn + `A<18` ẩn Calo/Macro AI; sinh lộ trình Gemini (và tắt mạng ra fallback mẫu an toàn 100%); RAG phân tầng gói; chat PT chuyển `Chỉ đọc` |
| **Sprint 6** | 11–12 | M8 trọn bộ (`#22`–`#23`), UAT/NFR (`#24`) + Release | **8,5d** (+1,5d) | Thông báo in-app/Web Push + Cron đủ bộ; Dashboard KPI + xuất `.xlsx` + Churn rule-based; vượt qua 10 kịch bản UAT chéo `X-01..X-10` & đo NFR; release `develop → main` |

> **Cắt phạm vi rõ ràng (không làm vỡ tiến độ 12 tuần):** 3 hạng mục nặng được tách thành **Phase mở rộng (P1/P2)** sau khi chốt 25 nhánh P0 (hoặc làm trong thời gian dư nếu vượt tiến độ): `#E1 feat/m3-face-verify` (P1, 4d), `#E2 feat/m6-gamification` (P1, 2d), `#E3 feat/m8-churn-ml-gated` (P2, 3d — chỉ bật khi đạt gate TBD-05).

### 2.3 Quy trình Git Convention bắt buộc (Branch → Commit → Push → PR → Squash Merge)

#### A. Mô hình nhánh
- `main`: Nhánh phát hành ổn định (chỉ nhận PR từ `develop` ở mốc Giữa kỳ cuối Sprint 3 `v0.5.0-midterm` và Bảo vệ cuối Sprint 6 `v1.0.0`). **Cấm commit trực tiếp.**
- `develop`: Nhánh tích hợp chính (tạo từ `main` và push lên `origin` ngay khi duyệt kế hoạch). Mọi nhánh làm việc tách từ `develop` và **Squash Merge** vào `develop`.
- Nhánh làm việc: `<type>/<scope>-<slug>` (chữ thường, gạch nối, 1–3 ngày công/nhánh):
  - `feat/m<n>-<slug>` · `ci/<slug>` · `chore/m<n>-<slug>` · `docs/<slug>` · `fix/m<n>-<slug>`

#### B. Quy ước Commit & PR Title (Conventional Commits 1.0.0)
```text
<type>(<scope>): <mô tả ngắn gọn <= 72 ký tự, tiếng Anh hoặc tiếng Việt nhất quán, không dấu chấm cuối>
```
- **Types hợp lệ:** `feat`, `fix`, `ci`, `chore`, `docs`, `refactor`, `test`, `perf`, `style`, `build`, `revert`.
- **Scopes chuẩn của dự án:** `plan`, `ci`, `m0`, `m1`, `m2`, `m3`, `m4`, `m5`, `m6`, `m7`, `m8`, `uat`, `client`, `server`, `ai`.
- **Quan trọng:** Vì dùng **Squash Merge**, **PR Title sẽ trở thành commit message duy nhất trên `develop`**. Do đó PR Title bắt buộc khớp `pr-title.yml` và có cùng định dạng Conventional Commits.

#### C. Chu trình 6 bước chuẩn cho TỪNG nhánh
```powershell
# 1. Đồng bộ develop mới nhất
git checkout develop; git pull origin develop

# 2. Tạo nhánh mới theo bảng §2.4
git checkout -b feat/m2-vnpay-ipn-sandbox

# 3. Code + chạy build/test cục bộ (client/server/ai) + rà DoD mục (i)

# 4. Commit theo Conventional Commits (có thể nhiều commit nhỏ trên nhánh)
git add <files>
git commit -m "feat(m2): add vnpay sandbox hmac-sha512 signing and idempotent ipn"

# 5. Push nhánh và tạo PR bằng GitHub CLI (PR Title đúng Git Convention)
git push -u origin feat/m2-vnpay-ipn-sandbox
gh pr create --base develop `
  --title "feat(m2): implement vnpay sandbox hmac signing and idempotent ipn" `
  --body "## Mục tiêu`n- Truy vết: REQ-09, REQ-10, BR-11, BR-31`n## Thay đổi chính`n- ...`n## Kiểm thử (DoD)`n- [x] Build & test local pass`n- [x] Không lộ secret/PII"

# 6. Chờ 4 CI workflow xanh -> Squash Merge & tự động xóa nhánh
gh pr checks --watch
gh pr merge --squash --delete-branch
git checkout develop; git pull origin develop
```
- **Quy tắc EF Core Migration:** Mỗi nhánh đổi schema tạo đúng 1 migration đặt tên `M<module>_<MoTa>` (VD `M2_AddInvoicesAndSubscriptions`). Tuyệt đối không sửa migration đã squash merge vào `develop`.

### 2.4 Bảng chia nhánh chi tiết theo thứ tự thực thi (25 nhánh trong 12 tuần + 3 nhánh mở rộng)

| # | Tên nhánh | PR Title mẫu (Git Convention) | Nội dung chính | Effort | Sprint | Phụ thuộc | CI kích hoạt |
|---|---|---|---|---:|---|---|---|
| 0 | `docs/update-12-week-plan` | `docs(plan): finalize 12-week roadmap, ci workflows and git conventions` | Đưa kế hoạch v1.0 vào `develop` | 0,5d | S1 | Push `develop` | `pr-title` |
| 1 | `ci/setup-github-workflows` | `ci(workflows): add github actions for client, server, ai-service and pr-title` | 4 file workflow CI + `SmartFitness.Tests` khung + `ai-service/tests/test_health.py` | 1,0d | S1 | `#0` | Cả 4 workflow |
| 2 | `chore/m0-docker-compose-env` | `chore(m0): fix docker-compose yaml, add minio and tunnel https guide` | Sửa `docker-compose.yml` (Postgres 16, Redis 7, MinIO), `.env.example` 3 tầng, dọn `README.md` | 1,0d | S1 | `#1` | `pr-title` |
| 3 | `feat/m0-backend-core-gating` | `feat(m0): scaffold dbcontext, event logs, rbac, service gating and hangfire` | `DbContext`, `event_logs`, chuẩn lỗi VN, helper `Asia/Ho_Chi_Minh`, JWT/RBAC, Service Gating BR-36, Hangfire, MinIO, SignalR khung | 2,5d | S1 | `#2` | `server`, `pr-title` |
| 4 | `feat/m0-pwa-shell-ui` | `feat(m0): setup vue router, pinia, tailwind v4, shadcn-vue and pwa shell` | Router, Pinia, Tailwind v4 + shadcn-vue + Lucide, `vite-plugin-pwa`, layout 4 role (Member bottom-nav ≥48dp), `src/platform/`, hướng dẫn cài PWA | 2,5d | S1 | `#2` | `client`, `pr-title` |
| 5 | `feat/m1-auth-security` | `feat(m1): implement auth, refresh token rotation, otp reset and account lock` | Đăng ký email/SĐT duy nhất, đăng nhập, quên MK (Mailtrap/Console OTP), BCrypt, refresh rotation, khóa/mở TK HV | 2,0d | S1 | `#3,#4` | `client`, `server` |
| 6 | `feat/m1-staff-pt-body-metrics` | `feat(m1): add staff/pt management, member injuries and body metrics snapshot` | CRUD Staff/PT (lương/đơn giá/% hoa hồng), hồ sơ HV + chấn thương gắn cờ, BMI/REE/TDEE server-side + snapshot + cờ `A<18` | 2,5d | S2 | `#5` | `client`, `server` |
| 7 | `feat/m2-plans-promotions` | `feat(m2): add membership plans, pt packages, promotions and renewal stacking` | CRUD gói HV/PT, khuyến mãi %/tiền + hạn/lượt, `Ngừng bán`, gia hạn cộng dồn, chặn 2 gói PT khác PT khi còn buổi | 2,0d | S2 | `#6` | `client`, `server` |
| 8 | `feat/m2-vnpay-ipn-sandbox` | `feat(m2): integrate vnpay sandbox hmac-sha512, idempotent ipn and querydr` | Tạo URL VNPay ký HMAC-SHA512, hạn 15p, IPN idempotent transaction theo `vnp_TxnRef`, QueryDR cron 5p (tối đa 3 lần), Return chỉ hiển thị | 2,5d | S2 | `#7` | `client`, `server` |
| 9 | `feat/m2-cash-freeze-switch-pt` | `feat(m2): add cash receipts, subscription freeze and pt reassignment` | Phiếu thu tiền mặt gắn Staff + đối soát ngày; bảo lưu HV ≥3 tháng (1 lần ≤30 ngày cộng bù); đổi PT giữ hoa hồng PT cũ | 2,5d | S2 | `#8` | `client`, `server` |
| 10 | `feat/m3-qr-dynamic-checkin` | `feat(m3): implement signed dynamic qr check-in with redis single-use token` | QR động ký số TTL 30–60s single-use Redis atomic consume, màn Staff xanh/đỏ `< 1,5s`, tự tắt camera 15s, log check-in + luật Streak 1 lần/ngày | 2,5d | S3 | `#9` | `client`, `server` |
| 11 | `feat/m4-pt-availability-booking` | `feat(m4): implement pt weekly availability and 120-minute overlap-safe booking` | Khung rảnh tuần + chặn đột xuất; đặt 120p cố định `[start,end)`, khóa CSDL chống race/chồng lấn, liền kề hợp lệ, cron hết hạn duyệt hoàn buổi | 3,0d | S3 | `#9` | `client`, `server` |
| 12 | `feat/m4-confirm-cancel-dispute` | `feat(m4): add two-way session confirmation, 3h cancel rule and no-show dispute` | 11 trạng thái `PT Booking`: hủy/dời mốc 3h, HV vắng 15p + khiếu nại 24h, PT xong 24h → HV xác nhận 24h → auto chốt, báo PT vắng → `Chờ giải quyết` | 2,5d | S3 | `#11` | `client`, `server` |
| 13 | `feat/m4-payroll-violations` | `feat(m4): implement monthly pt payroll snapshot, adjustments and violation ledger` | Bảng lương tháng (đơn giá snapshot + hoa hồng thực thu), chốt kỳ bất biến + dòng bù trừ kỳ sau, thang điểm vi phạm TBD-07 + miễn trừ audit | 1,5d | S3 | `#12` | `client`, `server` |
| 14 | `feat/m5-equipment-qr-maintenance` | `feat(m5): add gym equipment catalog, maintenance logs and static qr printing` | CRUD thiết bị 4 trạng thái, nhật ký bảo trì, QR tĩnh duy nhất + in QR, `Ngừng sử dụng` vô hiệu tra cứu giữ lịch sử | 2,0d | S4 | `#6` | `client`, `server` |
| 15 | `feat/m5-exercise-library-seed` | `feat(m5): add exercise library, injury warnings, qr scanner and core seed data` | CRUD bài tập (video ≤15MB MinIO, setup guide, thẻ chống chỉ định đóng), quét QR máy + cảnh báo đỏ chấn thương, seed 12–15 máy/30–40 bài/20–30 món | 2,5d | S4 | `#14` | `client`, `server` |
| 16 | `feat/m6-workout-plan-ai-extract` | `feat(m6): add manual workout plans and ai docx/pdf extraction with pt review` | Giáo án tay CRUD; `ai-service` bóc tách `.docx/.pdf` → JSON (`Tên bài/Sets/Reps/Nghỉ`), giới hạn 10 lượt/ngày/PT, timeout 15–20s, bắt buộc PT duyệt mới lưu | 2,5d | S4 | `#15,#11` | `client`, `server`, `ai` |
| 17 | `feat/m6-workout-player-offline` | `feat(m6): build interactive workout player, rest timer and indexeddb offline sync` | Player mobile-first, Wake Lock + fallback iOS<18.4, đồng hồ nghỉ bám `endTime` ±1s, IndexedDB offline **chỉ** nhật ký hiệp/tạ (`client_uuid` unique), đổi bài buổi, biểu đồ tiến độ & Streak | 2,5d | S4 | `#16` | `client`, `server` |
| 18 | `feat/m7-nutrition-targets-intake` | `feat(m7): implement deterministic 9-source nutrition targets and daily intake logs` | Engine định mức hằng ngày backend (9 nguồn TBD-06, sàn 1200/1500, kẹp BMI≥30, `A<18` tắt Calo/Macro AI), nhật ký nạp Ngày tập/Ngày nghỉ + bữa phụ chọn món sẵn | 2,5d | S5 | `#6,#15` | `client`, `server` |
| 19 | `feat/m7-ai-roadmap-keypool` | `feat(m7): add gemini key pool proxy, injury/equipment prefilter and roadmap fallback` | Backend Proxy + Gemini Key Pool (mã hóa, RR + failover 429/503), tiền lọc chấn thương & máy `Sẵn sàng`, hậu kiểm 100% `exercise_id`, retry 1, timeout 15–20s, fallback mẫu TDEE | 3,0d | S5 | `#18` | `client`, `server`, `ai` |
| 20 | `feat/m7-chatbot-rag-tiered` | `feat(m7): build subscription-tiered rag chatbot with faq cache and cursor pagination` | RAG phân tầng gói (Public vs Full), FAQ cache, rate-limit, từ chối y khoa + chuyển người thật, tải 20 tin `before_id` `< 500ms` giữ vị trí cuộn | 2,5d | S5 | `#19` | `client`, `server`, `ai` |
| 21 | `feat/m7-direct-chat-pt` | `feat(m7): implement realtime member-pt signalr chat with read-only lifecycle` | Chat trực tiếp HV↔PT SignalR `< 500ms`, ảnh ≤5MB, tự chuyển `Chỉ đọc` khi hết buổi/hết hạn/bảo lưu/đổi PT | 1,5d | S5 | `#11,#9` | `client`, `server` |
| 22 | `feat/m8-notifications-cron` | `feat(m8): add in-app/web-push notifications and scheduled hangfire maintenance jobs` | In-app SignalR `< 2s` + Web Push VAPID, badge chưa đọc, deep-link, tự dọn 30d/90d; cron nhắc PT/gói/vắng 7 ngày/expire/bảo lưu/Streak/chốt 24h; trần ≤1 giữ chân/7d | 3,0d | S6 | `#12,#9` | `client`, `server` |
| 23 | `feat/m8-dashboard-churn-rule` | `feat(m8): build admin kpi dashboard, xlsx/csv export and rule-based churn risk` | Dashboard KPI (doanh thu `Đã thanh toán`, giờ cao điểm, tỷ lệ gia hạn, phân bổ nguy cơ), xuất `.xlsx`/`.csv`, Churn rule-based vắng ≥7 ngày + ≤3 lý do + Admin duyệt | 2,5d | S6 | `#22` | `client`, `server` |
| 24 | `feat/uat-seed-nfr-security` | `test(uat): add 5k-member seed generator, cross-module uat suite and nfr benchmarks` | Seed 30 HV demo + generator 5.000 HV/500 check-in ngày; nghiệm thu chéo `X-01..X-10`; đo NFR/Lighthouse/bảo mật; khóa demo & release `develop → main` | 3,0d | S6 | `#23` | Cả 4 workflow |
| E1 | `feat/m3-face-verify` *(P1 mở rộng)* | `feat(m3): add on-device face liveness verification and aes-gcm encrypted vectors` | Enroll/verify on-device + EAR liveness, bảng `biometric_vectors` tách định danh, đồng thuận & rút xóa | +4,0d | Sau S6 / dư giờ | `#10` | `client`, `server` |
| E2 | `feat/m6-gamification` *(P1 mở rộng)* | `feat(m6): add workout badges and member leaderboard` | Huy hiệu thành tích & bảng xếp hạng nội bộ theo tuần/tháng | +2,0d | Sau S6 / dư giờ | `#17` | `client`, `server` |
| E3 | `feat/m8-churn-ml-gated` *(P2 — gate TBD-05)* | `feat(m8): add lightgbm churn model with shap explanations under tbd-05 gate` | Chỉ kích hoạt khi đạt ≥6 tháng dữ liệu, ≥300 HV, ≥50 mẫu churn, AUC ≥ 0,75 | +3,0d | Hậu đồ án | `#23` + Gate | `server`, `ai` |
| ⛔ | `feat/m6-pose-estimation` | **CẤM TẠO — ĐÃ LƯỢC BỎ HOÀN TOÀN Ở SRS v1.1** | Không thuộc phạm vi dự án | — | — | — | — |

---

## 3. Kế hoạch triển khai chi tiết từng Module (M0 → M8)

> Mỗi module có đủ 9 mục **(a)–(i)**. Tổng effort P0 khớp chính xác bảng §2.4 (**56 ngày sản xuất + 4 ngày buffer = 60 ngày**).

### Module 0 — Nền tảng, CI/CD, PWA Shell & Security Core (Sprint 1 · 7,0 ngày công)

- **(a) Mục tiêu & Truy vết:** Dựng khung kỹ thuật cho toàn bộ REQ; cài lõi `BR-36` (Service Gating middleware); chưa có TBD/State Machine riêng.
- **(b) Phụ thuộc:** Đầu vào: Không. Đầu ra: CI 4 workflow xanh, Docker Compose chạy được, `DbContext`, `event_logs`, RBAC/Gating middleware, Hangfire, MinIO Storage, SignalR khung, Vue PWA Shell + `src/platform/` cho M1–M8.
- **(c) Danh sách Task:**

| ID | Nhiệm vụ chi tiết | Nhóm | Ngày | Ưu tiên | Branch |
|---|---|---|---:|---|---|
| M0-CI-01 | Tạo `.github/workflows/{ci-client,ci-server,ci-ai-service,pr-title}.yml` (dùng `paths-filter` skip-safe), tạo `SmartFitness.Tests` khung và `ai-service/tests/test_health.py` | DevOps | 1,0 | P0 | `#1` |
| M0-DEV-01 | Viết lại `docker-compose.yml` chuẩn YAML (Postgres 16 + Redis 7 + MinIO), tạo `.env.example` cho 3 tầng, tách sạch `README.md` + hướng dẫn Cloudflare Tunnel/ngrok HTTPS | DevOps | 1,0 | P0 | `#2` |
| M0-BE-01 | Khởi tạo `SmartFitnessDbContext`, migration nền `M0_InitialFoundation`, bảng `event_logs`, middleware xử lý lỗi chuẩn tiếng Việt, helper `Asia/Ho_Chi_Minh` & format `VNĐ/DD-MM-YYYY` | BE | 1,25 | P0 | `#3` |
| M0-BE-02 | Thiết lập JWT + RBAC 4 vai trò, Service Gating middleware (`ISubscriptionGate` đọc trạng thái gói từ DB/cache ngắn), Hangfire PostgreSQL, MinIO `IFileStorage`, SignalR `/hubs/system` | BE | 1,25 | P0 | `#3` |
| M0-FE-01 | Cài `vue-router`, `pinia`, Tailwind CSS v4, `shadcn-vue` (Reka UI) + Lucide Icons, `@microsoft/signalr`, `idb`; dựng 4 layout theo role (Member bottom-nav 5 mục nút ≥48×48 dp) và API client tự refresh token | FE | 1,5 | P0 | `#4` |
| M0-FE-02 | Cấu hình `vite-plugin-pwa` (Workbox cache app shell `< 1s`), manifest Standalone, bọc `src/platform/` chờ Capacitor, màn hình hướng dẫn cài PWA Android 1 chạm & iOS Safari (Chia sẻ → Thêm vào màn hình chính) | FE | 1,0 | P0 | `#4` |

- **(d) Thiết kế dữ liệu trọng tâm:** `event_logs(id PK, actor_id nullable, actor_role, action, entity, entity_id, metadata_json_sanitized, ip_address, created_at timestamptz)` index `(created_at DESC)`, `(entity, entity_id)`; các bảng Hangfire tự tạo trong schema `hangfire`.
- **(e) Endpoints / WS / Cron / Web API:** `GET /health` ở cả 3 service; SignalR `/hubs/system`; Hangfire Dashboard `/hangfire` (chỉ bật ở `Development` hoặc Admin); Web APIs: `beforeinstallprompt`, `ServiceWorker`.
- **(f) Màn hình theo vai trò:** 4 khung vỏ điều hướng (Admin Desktop Sidebar, Staff Desktop Quầy, PT Responsive PWA, Member Mobile-first Bottom Nav 5 mục) + trang Trạng thái mất kết nối & Hướng dẫn cài PWA.
- **(g) Điều kiện biên, Concurrency & Fallback:** Mất mạng khi mở app → Service Worker tải app shell `< 1s` + banner tiếng Việt "Đang ngoại tuyến", không trắng trang; lỗi 500 backend luôn trả JSON tiếng Việt thống nhất + `traceId`.
- **(h) Bảo mật & Audit:** CORS giới hạn đúng origin frontend + tunnel URL; `event_logs` tự lọc field nhạy cảm (`password`, `token`, `secret`, `vector`, `card`); không commit `.env` (kiểm tra `.gitignore`).
- **(i) DoD & Kiểm thử nghiệm thu:**
  - *Happy path:* `docker compose up -d` lên đủ Postgres/Redis/MinIO; 4 CI workflow xanh trên PR mẫu; mở app qua Tunnel HTTPS cài được PWA trên điện thoại; 4 layout role hiển thị đúng.
  - *Negative/Edge:* Tắt Backend → FE hiện thông báo lỗi tiếng Việt không crash; gọi API được gắn `[RequireActiveMembership]` khi chưa có gói → backend trả `403` JSON tiếng Việt (không chỉ ẩn nút ở FE).

---

### Module 1 — Xác thực, Phân quyền, Nhân sự & Hồ sơ thể trạng (Sprint 1–2 · 4,5 ngày công)

- **(a) Mục tiêu & Truy vết:** `REQ-01..06`; `BR-06`, `BR-25`, `BR-35`, `BR-36`. **Phân biệt cứng:** Khóa tài khoản (`users.is_locked = true`) thu hồi phiên + hủy lịch PT tương lai không trừ buổi, **KHÔNG** đóng băng/cộng bù ngày gói như Bảo lưu (M2).
- **(b) Phụ thuộc:** Đầu vào: M0. Đầu ra: Tài khoản/Role cho M2–M8; `member_profiles` + `injuries` + cờ `A < 18` cho M5, M6, M7; sự kiện `MemberLocked` móc sang hủy lịch PT (M4).
- **(c) Danh sách Task:**

| ID | Nhiệm vụ chi tiết | Nhóm | Ngày | Ưu tiên | Branch |
|---|---|---|---:|---|---|
| M1-BE-01 | Đăng ký (email/SĐT duy nhất), đăng nhập BCrypt, refresh token rotation + thu hồi tức thì, quên/đặt lại MK qua OTP (Mailtrap/Console), khóa & mở khóa TK HV (có hook hủy lịch PT tương lai) | BE | 1,25 | P0 | `#5` |
| M1-FE-01 | Màn hình Đăng ký, Đăng nhập, Quên/Đổi MK, phân luồng tự động theo Role; màn Admin khóa/mở TK HV có nhập lý do bắt buộc | FE | 0,75 | P0 | `#5` |
| M1-BE-02 | CRUD tài khoản Lễ tân (không giới hạn số lượng) & PT (lương cứng, đơn giá/buổi, % hoa hồng mặc định theo TBD-02) | BE | 0,75 | P0 | `#6` |
| M1-BE-03 | Hồ sơ HV, danh mục chấn thương chuẩn hóa (thêm chấn thương mới → bật cờ cảnh báo lộ trình hiện tại, không tự xóa bài), tính BMI/REE/TDEE 100% server-side + lưu snapshot + `formula_version`, cờ `A < 18` tắt tự tính REE/TDEE | BE | 1,0 | P0 | `#6` |
| M1-FE-02 | Màn Admin quản lý Nhân sự (Staff/PT); màn Member Hồ sơ thể trạng, biểu đồ lịch sử chỉ số & Khai báo chấn thương | FE | 0,75 | P0 | `#6` |

- **(d) Thiết kế dữ liệu trọng tâm:**
  - `users(id PK, email UNIQUE nullable, phone UNIQUE nullable, password_hash, full_name, role, is_locked, locked_reason, created_at)` — ràng buộc CHECK ít nhất 1 trong `email`/`phone` khác null.
  - `refresh_tokens(id PK, user_id FK, token_hash UNIQUE, expires_at, revoked_at, replaced_by_id)`.
  - `staff_profiles(user_id PK/FK, hired_at, status)`, `pt_profiles(user_id PK/FK, tier, base_salary_vnd, session_rate_vnd, commission_percent, bio)`.
  - `member_profiles(user_id PK/FK, dob, gender, height_cm, weight_kg, activity_level, goal, has_active_injury_alert)`.
  - `body_measurements(id PK, member_id FK, height_cm, weight_kg, bmi, ree_kcal nullable, tdee_kcal nullable, is_under_18, formula_version, measured_at)` — **snapshot bất biến** (chỉ INSERT).
  - `member_injuries(id PK, member_id FK, injury_code, severity, note, is_active, created_at)`.
- **(e) Endpoints:** `POST /api/v1/auth/{register,login,refresh,logout,forgot-password,reset-password}`; `GET/POST/PATCH /api/v1/admin/staff`, `/api/v1/admin/pts`, `POST /api/v1/admin/members/{id}/{lock,unlock}`; `GET/PATCH /api/v1/member/profile`; `GET/POST /api/v1/member/body-measurements`; `GET/POST/PATCH /api/v1/member/injuries`.
- **(f) Màn hình theo vai trò & Service Gating:** Admin quản lý Staff/PT/khóa HV; Member quản lý hồ sơ (khi gói hết hạn/bảo lưu vẫn được xem hồ sơ & lịch sử đo đúng BR-36); PT xem hồ sơ/chấn thương của HV được phân công.
- **(g) Điều kiện biên, Concurrency & Fallback:** Trùng email hoặc SĐT → `409 Conflict` chỉ rõ trường trùng; đổi ngày sinh thành `< 18` tuổi (tính theo ngày hiện tại `Asia/Ho_Chi_Minh`) → server trả `ree_kcal = null, tdee_kcal = null`; không xóa cứng tài khoản đã phát sinh dữ liệu; khóa TK thu hồi toàn bộ refresh token + đẩy blacklist ngắn vào Redis để vô hiệu hóa access token hiện tại ngay lập tức.
- **(h) Bảo mật & Audit:** BCrypt work factor ≥ 11; dữ liệu chấn thương chỉ HV, PT phụ trách và Admin được truy cập; ghi `event_logs` cho mọi thao tác tạo/sửa Staff/PT, khóa/mở TK, thêm/cập nhật chấn thương.
- **(i) DoD & Kiểm thử nghiệm thu:**
  - *Happy path:* Đăng ký HV, đăng nhập, refresh token, Admin tạo Staff/PT, cập nhật cân nặng sinh snapshot BMI/REE/TDEE.
  - *Negative/Edge:* HV `A < 18` không hiện REE/TDEE ở cả API lẫn UI; đăng nhập bằng TK bị khóa → `403` tiếng Việt; gửi `height_cm = 0` hoặc `weight_kg = -5` bị server từ chối `400`; thêm chấn thương mới bật `has_active_injury_alert = true` mà không xóa lịch sử cũ.

---

### Module 2 — Gói tập, Thanh toán VNPay/Tiền mặt, Bảo lưu & Đổi PT (Sprint 2 · 7,0 ngày công)

- **(a) Mục tiêu & Truy vết:** `REQ-07..13`; `BR-08..12`, `BR-30`, `BR-31`, `BR-32`; `TBD-01`. State Machines: `Invoice` (`Chờ thanh toán | Đã thanh toán | Thất bại | Hết hạn`), `Subscription HV` (`Đang hoạt động | Đang bảo lưu | Hết hạn`), `Subscription PT` (`Đang hoạt động | Hết buổi | Hết hạn`).
- **(b) Phụ thuộc:** Đầu vào: M1. Đầu ra: Trạng thái gói cho Service Gating (`BR-36`), Check-in (M3), Đặt lịch PT (M4), RAG phân tầng & Chat PT (M7), nguồn doanh thu thực thu từ `Invoice.Đã thanh toán` cho Dashboard (M8).
- **(c) Danh sách Task:**

| ID | Nhiệm vụ chi tiết | Nhóm | Ngày | Ưu tiên | Branch |
|---|---|---|---:|---|---|
| M2-BE-01 | CRUD Gói HV, Gói PT, Mã khuyến mãi (`%` hoặc số tiền cố định, hạn dùng, giới hạn lượt), trạng thái `Ngừng bán` (không bán mới, giữ hiệu lực HV cũ), gia hạn cộng dồn ngày, chặn mua gói PT thứ 2 khác PT khi còn buổi | BE | 1,25 | P0 | `#7` |
| M2-FE-01 | Giao diện Admin quản lý gói/khuyến mãi; Member xem danh sách gói, áp mã giảm giá, xem gói hiện tại & lịch sử mua | FE | 0,75 | P0 | `#7` |
| M2-BE-02 | Tích hợp VNPay Sandbox v2.1.0: tạo URL ký HMAC-SHA512, `vnp_ExpireDate` = 15p, IPN Webhook idempotent theo `vnp_TxnRef` trong DB transaction + lock, cron QueryDR mỗi 5p cho đơn chờ >3p (tối đa 3 lần), Return URL chỉ đọc trạng thái hiển thị | BE | 1,75 | P0 | `#8` |
| M2-FE-02 | Luồng thanh toán Member: trang xác nhận đơn → chuyển hướng VNPay → trang kết quả Return (polling trạng thái IPN nếu IPN đến chậm vài giây) | FE | 0,75 | P0 | `#8` |
| M2-BE-03 | Phiếu thu tiền mặt tại quầy gắn `staff_id` + báo cáo đối soát theo ngày; Bảo lưu gói HV `≥ 3 tháng` (1 lần/gói, `≤ 30 ngày`, cộng bù đúng số ngày thực tế, hook xử lý lịch PT); Đổi PT phụ trách giữ nguyên snapshot hoa hồng PT bán cũ | BE | 1,75 | P0 | `#9` |
| M2-FE-03 | Màn Staff quầy thu tiền mặt, đối soát ngày, thao tác bảo lưu; màn Admin/Staff đổi PT phụ trách | FE | 0,75 | P0 | `#9` |

- **(d) Thiết kế dữ liệu trọng tâm:**
  - `membership_plans(id, name, duration_days, price_vnd, is_active, discontinued_at)`, `pt_packages(id, name, total_sessions, validity_days, price_vnd, commission_percent_override, is_active, discontinued_at)`.
  - `promotions(id, code UNIQUE, discount_type, discount_value, max_uses, used_count, valid_from, valid_to, is_active)`.
  - `invoices(id PK, member_id FK, plan_kind, plan_id, promotion_id nullable, original_amount_vnd, discount_amount_vnd, final_amount_vnd, payment_method, status, vnp_txn_ref UNIQUE, vnp_transaction_no, staff_id nullable, paid_at, expires_at, created_at)` — **bất biến khi `status = Paid`**.
  - `subscriptions(id PK, member_id FK, kind [Hv|Pt], plan_id, invoice_id FK, status, start_at, end_at, total_sessions nullable, used_sessions, held_sessions, assigned_pt_id nullable, seller_pt_id nullable, commission_rate_snapshot, freeze_used boolean)`.
  - `freeze_records(id PK, subscription_id FK, requested_by, start_date, end_date, actual_days, status, created_at)`.
  - `pt_reassignments(id PK, subscription_id FK, old_pt_id, new_pt_id, effective_at, reason, actor_id)` — bảo đảm hoa hồng bán gói thuộc `seller_pt_id`, buổi tập sau `effective_at` tính cho `new_pt_id`.
- **(e) Endpoints & Cron:** `GET/POST/PATCH /api/v1/plans`, `/api/v1/pt-packages`, `/api/v1/promotions`; `POST /api/v1/orders`; `GET /api/v1/payments/vnpay/return`; `GET/POST /api/v1/payments/vnpay/ipn` (không JWT, kiểm chữ ký bắt buộc); `POST /api/v1/payments/cash`; `GET /api/v1/staff/reconciliation?date=`; `POST /api/v1/subscriptions/{id}/freeze`; `POST /api/v1/subscriptions/{id}/switch-pt`; Cron Hangfire: `VnPayQueryDrJob` (mỗi 5 phút) & `ExpirePendingInvoicesJob`.
- **(f) Màn hình theo vai trò & Service Gating:** Member chưa gói/hết hạn/bảo lưu **vẫn truy cập được** trang Gói tập, Lịch sử hóa đơn và nút Mua/Gia hạn (BR-36); Staff có quầy thu + đối soát ngày; Admin quản lý danh mục gói & khuyến mãi.
- **(g) Điều kiện biên, Concurrency & Fallback:**
  - **Return URL tuyệt đối không kích hoạt gói** — chỉ IPN (hoặc QueryDR xác nhận thành công) mới đổi `Invoice → Paid` và cộng dồn gói.
  - 2 request IPN cùng `vnp_TxnRef` tới đồng thời → dùng `SELECT ... FOR UPDATE` + `UNIQUE(vnp_txn_ref)` để xử lý đúng 1 lần, lần sau trả `{"RspCode":"02","Message":"Order already confirmed"}`.
  - Chữ ký HMAC sai → trả mã lỗi `97`, ghi `event_logs`, không đổi trạng thái.
  - Tiền mặt & VNPay đều tính hoa hồng trên `final_amount_vnd` (sau giảm giá). Không có tính năng hoàn tiền online (ngoài phạm vi).
- **(h) Bảo mật & Audit:** `vnp_HashSecret` chỉ lưu biến môi trường backend; mọi phiếu thu tiền mặt, bảo lưu, đổi PT và IPN đều ghi `event_logs` kèm `actor_id`/`vnp_txn_ref`.
- **(i) DoD & Kiểm thử nghiệm thu:**
  - *Happy path:* Mua gói qua VNPay Sandbox → IPN về → gói `Đang hoạt động`; mua gia hạn khi gói đang còn 10 ngày → ngày hết hạn cộng dồn đúng từ ngày hết hạn cũ; thu tiền mặt khớp đối soát ngày.
  - *Negative/Edge:* Gửi lặp IPN 3 lần → ngày hết hạn không đổi; gọi Return URL trước khi có IPN → gói chưa kích hoạt; bảo lưu gói 1 tháng → bị chặn `400`; mua gói PT thứ 2 khác PT khi gói cũ còn buổi → bị chặn `409`.

---

### Module 3 — Check-in QR động (P0) & Khuôn mặt (P1 mở rộng) (Sprint 3 · 2,5 ngày P0 | +4,0 ngày P1)

- **(a) Mục tiêu & Truy vết:** `REQ-14..17`; `BR-13`, `BR-14`, `BR-26`, `BR-27`; `TBD-03`.
- **(b) Phụ thuộc:** Đầu vào: M1 (`users`), M2 (gói HV `Đang hoạt động`). Đầu ra: `checkin_logs` cho Streak (M6), cảnh báo vắng ≥7 ngày & mật độ giờ cao điểm (M8).
- **(c) Danh sách Task:**

| ID | Nhiệm vụ chi tiết | Nhóm | Ngày | Ưu tiên | Branch |
|---|---|---|---:|---|---|
| M3-BE-01 | Sinh QR động ký số HMAC/JWT ngắn hạn TTL 30–60s, lưu `jti` vào Redis single-use (`GETDEL` atomic), kiểm tra trạng thái TK + gói HV `Đang hoạt động`, ghi `checkin_logs`, áp luật Streak tính tối đa 1 lần/ngày (`Asia/Ho_Chi_Minh`) | BE | 1,25 | P0 | `#10` |
| M3-FE-01 | Member màn hình QR động tự làm mới + đồng hồ đếm ngược TTL; Staff màn hình quét webcam (≥720p) phản hồi Xanh/Đỏ `< 1,5s`, tự tắt camera sau 15s không hoạt động, nhập mã dự phòng | FE | 1,25 | P0 | `#10` |
| M3-BE-02 | *(Mở rộng P1)* Bảng `biometric_vectors` tách khỏi định danh, mã hóa AES-256-GCM, luồng đồng thuận riêng & rút đồng thuận vô hiệu ngay + cron xóa DB ≤24h | BE | 2,0 | P1 | `E1` |
| M3-FE-02 | *(Mở rộng P1)* Enroll/Verify khuôn mặt on-device, kiểm tra liveness EAR chớp mắt `<0,20 → >0,25` hoặc xoay đầu 10–25° ≤5s; lỗi 2 lần tự chuyển QR | FE/AI | 2,0 | P1 | `E1` |

- **(d) Thiết kế dữ liệu trọng tâm:**
  - Redis key `qr:checkin:{jti}` (value = `member_id`, TTL 60s, tiêu thụ bằng `GETDEL` nguyên tử).
  - `checkin_logs(id PK, member_id FK, method [Qr|Face], staff_id FK, status [Success|Rejected], reject_reason nullable, checked_in_at timestamptz)` index `(member_id, checked_in_at DESC)`, `(checked_in_at)` cho biểu đồ giờ cao điểm.
  - *(P1)* `face_consents(user_id PK/FK, consented_at, withdrawn_at)` tách riêng `biometric_vectors(vector_id PK, subject_token UNIQUE, ciphertext, iv, key_version)`.
- **(e) Endpoints & Web API:** `POST /api/v1/checkin/qr-token` (Member); `POST /api/v1/checkin/qr/verify` (Staff); `GET /api/v1/checkin/logs`; *(P1)* `POST /api/v1/face/{enroll,verify}`, `DELETE /api/v1/face/consent`; Web API: `navigator.mediaDevices.getUserMedia` (qua `src/platform/camera.ts`).
- **(f) Màn hình theo vai trò & Service Gating:** Member có gói `Đang hoạt động` mới tạo được QR (hết hạn/bảo lưu bị chặn ở backend BR-36 + hiện nút gia hạn); Staff màn hình Check-in toàn màn hình Xanh/Đỏ rõ ràng kèm ảnh đại diện & ngày hết hạn gói.
- **(g) Điều kiện biên, Concurrency & Fallback:** Quét trùng ảnh chụp màn hình QR hoặc quá TTL 60s → màn hình Đỏ "Mã QR đã sử dụng hoặc hết hạn"; HV ra vào nhiều lần trong 1 ngày đều cho phép check-in hợp lệ nhưng Streak chỉ cộng 1 ngày; không cấp quyền camera → tự hiện ô nhập mã ngắn dự phòng.
- **(h) Bảo mật & Audit:** Không lưu ảnh chụp khuôn mặt gốc; token QR không chứa PII thuần; mọi lượt từ chối check-in (gói hết hạn/TK khóa/QR giả) đều ghi `checkin_logs` + `event_logs`.
- **(i) DoD & Kiểm thử nghiệm thu:**
  - *Happy path:* Quét QR từ điện thoại vào webcam laptop Staff ra Xanh `< 1,5s` (95% trên 30 lượt thử).
  - *Negative/Edge:* Quét lại đúng QR vừa dùng → Đỏ ngay; HV đang bảo lưu/hết gói → Đỏ kèm lý do tiếng Việt; không quét trong 15s → camera tự tắt giải phóng phần cứng.

---

### Module 4 — Lịch PT 120p, Xác nhận 2 chiều & Bảng lương (Sprint 3 · 7,0 ngày công)

- **(a) Mục tiêu & Truy vết:** `REQ-18..22`; `BR-09`, `BR-15..22`, `BR-30`, `BR-33`, `BR-34`, `BR-35`; `TBD-02`, `TBD-07`. State Machine `PT Booking` đủ 11 trạng thái. **Phân biệt cứng:** Tự tập HV không giới hạn 120p (`BR-34`) ≠ Buổi PT cố định 120p (`[start, end)`).
- **(b) Phụ thuộc:** Đầu vào: M1 (PT/HV, khóa TK), M2 (gói PT còn buổi, bảo lưu). Đầu ra: Buổi hợp lệ + hoa hồng cho bảng lương; lịch PT cho M6 (gắn buổi tập), M7 (chat PT `Chỉ đọc`), M8 (nhắc trước 1–2h).
- **(c) Danh sách Task:**

| ID | Nhiệm vụ chi tiết | Nhóm | Ngày | Ưu tiên | Branch |
|---|---|---|---:|---|---|
| M4-BE-01 | Khung rảnh định kỳ tuần + chặn bận đột xuất của PT; đặt lịch 120p cố định `[start, end)`, khóa CSDL (`btree_gist` exclusion constraint + transaction) chống chồng lấn/race, cho phép liền kề; trừ `held_sessions` nguyên tử; cron tự hết hạn duyệt (trước giờ bắt đầu 1h hoặc quá 24h) hoàn buổi giữ chỗ | BE | 2,0 | P0 | `#11` |
| M4-FE-01 | Màn PT thiết lập lịch rảnh/bận & duyệt lịch; màn Member chọn khung giờ PT rảnh & xem lịch của tôi | FE | 1,0 | P0 | `#11` |
| M4-BE-02 | Luồng chuyển trạng thái đủ 11 trạng thái: hủy/dời mốc `≥ 3h` (không mất buổi) vs `< 3h` (`Hủy muộn` trừ 1 buổi + 1 công PT), HV vắng sau 15p (`Vắng mặt` + khiếu nại 24h), PT báo hoàn thành trong 24h → HV xác nhận/khiếu nại 24h → cron auto `Hoàn thành`, HV báo `PT vắng mặt` → `Chờ giải quyết` | BE | 1,5 | P0 | `#12` |
| M4-FE-02 | Màn hình xử lý buổi PT cho HV/PT/Admin (nút xác nhận, khiếu nại có lý do, cảnh báo rõ luật 3h trước khi hủy) | FE | 1,0 | P0 | `#12` |
| M4-BE-03 | Bảng lương tháng PT: lương cứng + buổi hợp lệ × `rate_snapshot` + hoa hồng thực thu từ `Invoice.Paid`; chốt kỳ bất biến + dòng bù trừ kỳ sau; sổ cái điểm vi phạm PT (`TBD-07`) + Admin miễn trừ có lý do & audit | BE | 1,0 | P0 | `#13` |
| M4-FE-03 | Màn Admin tính/chốt bảng lương tháng, xem sổ điểm vi phạm & miễn trừ; màn PT xem phiếu lương tháng | FE | 0,5 | P0 | `#13` |

- **(d) Thiết kế dữ liệu trọng tâm:**
  - `pt_weekly_availabilities(id, pt_id FK, day_of_week, start_time, end_time)`, `pt_blocked_slots(id, pt_id FK, start_at, end_at, reason)`.
  - `pt_bookings(id PK, member_id FK, pt_id FK, subscription_id FK, start_at, end_at, status, session_rate_snapshot_vnd, cancelled_by nullable, cancel_reason, pt_completed_at, member_confirmed_at, dispute_deadline_at, created_at)` — ràng buộc PostgreSQL **EXCLUDE USING gist** `(pt_id WITH =, tstzrange(start_at, end_at, '[)') WITH &&) WHERE (status IN ('Pending','Approved'))` để chống tuyệt đối chồng lấn & cho phép liền kề `[08:00, 10:00)` + `[10:00, 12:00)`.
  - `booking_status_history(id, booking_id FK, from_status, to_status, actor_id, note, created_at)`.
  - `payroll_periods(id, pt_id FK, year_month, base_salary_vnd, sessions_count, session_pay_vnd, commission_vnd, adjustment_vnd, total_vnd, status [Draft|Locked], locked_at)` — `UNIQUE(pt_id, year_month)`, bất biến khi `Locked`.
  - `pt_violation_ledger(id, pt_id FK, booking_id FK, violation_type, points, explanation, waived_by nullable, waive_reason, created_at)`.
- **(e) Endpoints & Cron:** `GET/PUT /api/v1/pt/availability`, `POST /api/v1/pt/blocked-slots`; `POST /api/v1/bookings`, `POST /api/v1/bookings/{id}/{approve,reject,cancel,reschedule,pt-complete,member-confirm,dispute,report-member-noshow,report-pt-noshow,admin-resolve}`; `POST /api/v1/admin/payroll/generate`, `POST /api/v1/admin/payroll/{id}/lock`, `POST /api/v1/admin/violations/{id}/waive`; Cron Hangfire: `ExpireUnapprovedBookingsJob`, `AutoCompleteBookings24hJob`.
- **(f) Màn hình theo vai trò & Service Gating:** Member chỉ đặt được khi có gói HV `Đang hoạt động` + gói PT còn buổi khả dụng (`total - used - held > 0`); PT xem lịch tuần & hàng đợi duyệt; Admin xử lý tranh chấp `Chờ giải quyết`, chốt lương & miễn trừ vi phạm.
- **(g) Điều kiện biên, Concurrency & Fallback:** 2 HV gửi đặt cùng khung giờ PT đồng thời → 1 thành công, 1 nhận `409 Conflict` tiếng Việt; mốc 3h tính chính xác theo `Asia/Ho_Chi_Minh`; phân tách rõ 4 nhánh: Hủy ≥3h ≠ Hủy <3h ≠ HV vắng 15p ≠ PT vắng mặt bằng state machine thuần trong `SmartFitness.Core/Rules/`.
- **(h) Bảo mật & Audit:** Đơn giá buổi snapshot lúc đặt (tăng lương PT sau đó không hồi tố buổi cũ); đổi PT không đổi hoa hồng gói cũ; mọi quyết định Admin giải quyết khiếu nại & miễn trừ vi phạm bắt buộc ghi lý do vào `event_logs`.
- **(i) DoD & Kiểm thử nghiệm thu:**
  - *Happy path:* Đặt → PT duyệt → PT báo xong → HV xác nhận → `Hoàn thành` +1 công; đặt 2 buổi liền kề 08:00–10:00 và 10:00–12:00 thành công; chốt lương tháng khớp công thức.
  - *Negative/Edge:* Đặt trùng 09:00–11:00 khi đã có 08:00–10:00 → bị CSDL chặn `409`; hủy trước 2h59p → `Hủy muộn` trừ 1 buổi +1 công PT; quá hạn duyệt → cron hoàn `held_sessions`; khóa TK HV → lịch tương lai hủy không mất buổi.

---

### Module 5 — Thiết bị, Thư viện bài tập, QR tại máy & Seed lõi (Sprint 4 · 4,5 ngày công)

- **(a) Mục tiêu & Truy vết:** `REQ-23..25`; `BR-02`, `BR-03`, `BR-04`, `BR-07`; `TBD-04` (media `≤ 15MB`). State Machine `Gym Equipment`: `Sẵn sàng | Đang bảo trì | Hỏng | Ngừng sử dụng` (không có "máy bận", không đặt chỗ máy).
- **(b) Phụ thuộc:** Đầu vào: M1 (`member_injuries`). Đầu ra: Trạng thái máy & thẻ chống chỉ định cho tiền lọc AI (M7) và đổi bài buổi tập (M6); thư viện bài + 20–30 món ăn seed chuẩn cho M6 và M7.
- **(c) Danh sách Task:**

| ID | Nhiệm vụ chi tiết | Nhóm | Ngày | Ưu tiên | Branch |
|---|---|---|---:|---|---|
| M5-BE-01 | CRUD thiết bị 4 trạng thái, nhật ký bảo trì, sinh mã QR tĩnh duy nhất (không PII), vô hiệu hóa tra cứu khi `Ngừng sử dụng` nhưng giữ lịch sử bảo trì | BE | 1,0 | P0 | `#14` |
| M5-FE-01 | Màn Admin quản lý thiết bị, nhật ký bảo trì & trang in mã QR dán máy | FE | 1,0 | P0 | `#14` |
| M5-BE-02 | CRUD thư viện bài tập (nhóm cơ chính/phụ, độ khó, setup guide, thẻ chống chỉ định theo danh mục đóng, upload video MP4/WebM `≤ 15MB` lên MinIO kiểm type/size ở server); API tra cứu theo mã QR kèm đối chiếu chấn thương của HV đang đăng nhập | BE | 1,0 | P0 | `#15` |
| M5-FE-02 | Màn Admin thư viện bài tập; màn Member/PT quét QR tại máy (`src/platform/camera.ts`) + nhập mã tay dự phòng + cảnh báo đỏ khi trùng chấn thương | FE | 1,0 | P0 | `#15` |
| M5-DATA-01 | Script seed idempotent (`--seed`): 12–15 thiết bị (đủ 4 trạng thái), 30–40 bài tập chuẩn có thẻ chống chỉ định & setup guide, 20–30 món ăn Việt Nam có Calo/Protein/Carb/Fat | Data | 0,5 | P0 | `#15` |

- **(d) Thiết kế dữ liệu trọng tâm:**
  - `gym_equipment(id PK, code UNIQUE, name, zone, status, created_at)`, `equipment_maintenance_logs(id, equipment_id FK, note, status_after, actor_id, created_at)`.
  - `exercises(id PK, name, equipment_id FK nullable, primary_muscle, secondary_muscles_json, difficulty, setup_guide, video_url, thumbnail_url, is_active)`.
  - `exercise_contraindications(exercise_id FK, injury_code, PRIMARY KEY(exercise_id, injury_code))` — khớp cùng danh mục đóng `injury_code` của `member_injuries` (M1).
  - `food_items(id PK, name, serving_unit, calories, protein_g, carb_g, fat_g, meal_tags_json, is_snack_allowed)` — dùng chung cho M7.
- **(e) Endpoints & Web API:** `GET/POST/PATCH /api/v1/equipment`, `POST /api/v1/equipment/{id}/maintenance`; `GET/POST/PATCH /api/v1/exercises`, `POST /api/v1/exercises/{id}/video`; `GET /api/v1/equipment/{code}/exercises`; Web API: `getUserMedia`.
- **(f) Màn hình theo vai trò:** Admin quản trị thiết bị/bài tập & in QR; Member/PT quét QR tại máy xem hướng dẫn setup + cảnh báo chấn thương đỏ (HV hết hạn vẫn xem được tra cứu cơ bản hay bị gate theo cấu hình BR-36 — mặc định chặn ở backend nếu gói không Active).
- **(g) Điều kiện biên, Concurrency & Fallback:** Quét máy `Đang bảo trì`/`Hỏng`/`Ngừng sử dụng` → hiện cảnh báo trạng thái rõ ràng thay vì cho tập bình thường; video lỗi mạng → fallback ảnh minh họa + setup guide dạng chữ.
- **(h) Bảo mật & Audit:** Server kiểm tra magic bytes + extension + kích thước `≤ 15MB` khi upload video; QR tĩnh chỉ chứa `equipment.code`, không chứa dữ liệu cá nhân; mọi đổi trạng thái thiết bị ghi `event_logs`.
- **(i) DoD & Kiểm thử nghiệm thu:**
  - *Happy path:* Chạy seed ra đủ 12–15 thiết bị, 30–40 bài tập, 20–30 món; quét QR máy hiện đúng danh sách bài; HV có chấn thương đầu gối thấy viền/nhãn đỏ trên bài Squat nặng.
  - *Negative/Edge:* Upload file `.exe` hoặc video `> 15MB` bị chặn `400/413`; chuyển máy sang `Ngừng sử dụng` → quét QR báo "Thiết bị đã ngừng sử dụng" nhưng Admin vẫn xem được nhật ký bảo trì cũ.

---

### Module 6 — Giáo án PT, Bóc tách AI, Tập tương tác Offline & Tiến độ (Sprint 4 · 5,0 ngày P0 | +2,0 ngày P1)

- **(a) Mục tiêu & Truy vết:** `REQ-26..30`; `BR-03`, `BR-05`, `BR-14`, `BR-25`; `TBD-04` (10 lượt bóc tách/ngày/PT, timeout 15–20s).
- **(b) Phụ thuộc:** Đầu vào: M5 (thư viện bài, trạng thái máy), M4 (buổi PT). Đầu ra: Nhật ký hiệp/tiến độ tập luyện cho M8 báo cáo & theo dõi Streak.
- **(c) Danh sách Task:**

| ID | Nhiệm vụ chi tiết | Nhóm | Ngày | Ưu tiên | Branch |
|---|---|---|---:|---|---|
| M6-BE-01 | CRUD giáo án PT theo buổi (`Draft | Published`), ưu tiên kế hoạch PT làm mặc định (bản AI M7 hiển thị tab tham khảo, không ghi đè), API proxy gửi file sang `ai-service` kèm hạn mức 10 lượt/ngày/PT & bắt buộc cờ `reviewed_by_pt = true` mới lưu được | BE | 0,75 | P0 | `#16` |
| M6-AI-01 | `ai-service/app/extract.py`: bóc tách `.docx`/`.pdf` → JSON chuẩn (`ten_bai, sets, reps, nghi_giay`), ánh xạ gần đúng vào thư viện bài tập (fuzzy/keyword + Gemini khi cần), timeout 15–20s | AI | 1,0 | P0 | `#16` |
| M6-FE-01 | Màn PT soạn giáo án tay, upload `.docx`/`.pdf` & màn hình rà soát/chỉnh sửa JSON bắt buộc xác nhận trước khi lưu | FE | 0,75 | P0 | `#16` |
| M6-FE-02 | Player buổi tập Mobile-first (nút ≥48dp): video loop `playsinline muted autoplay`, Wake Lock (`src/platform/wakeLock.ts`) + hướng dẫn fallback iOS `< 18.4`, đồng hồ nghỉ tính theo `endTime` server (sai số `≤ ±1s`), Web Audio, Vibration có điều kiện; đổi bài tương đương **chỉ buổi hiện tại** khi máy bảo trì | FE | 1,25 | P0 | `#17` |
| M6-FE-03 | IndexedDB offline-first (`src/platform/offlineDb.ts`) **chỉ dành cho nhật ký hiệp tập & mức tạ**: sinh `client_uuid` v4, tự đồng bộ batch khi có mạng, xung đột hiển thị hộp thoại chọn giữ (không tự ghi đè im lặng) | FE | 0,75 | P0 | `#17` |
| M6-BE-02 | Batch sync API idempotent theo `client_uuid`, biểu đồ tiến độ mức tạ/khối lượng tập (HV & PT phụ trách), tính Streak (nghỉ 1 ngày xen kẽ vẫn giữ chuỗi, nghỉ `≥ 2` ngày liên tiếp reset về 0) | BE | 0,5 | P0 | `#17` |
| M6-P1-01 | *(Mở rộng P1)* Huy hiệu thành tích & bảng xếp hạng nội bộ | BE/FE | 2,0 | P1 | `E2` |

- **(d) Thiết kế dữ liệu trọng tâm:**
  - `workout_plans(id PK, member_id FK, pt_id FK nullable, source [PtManual|PtAiExtract], status [Draft|Published], reviewed_by_pt boolean, created_at)`.
  - `workout_plan_items(id, plan_id FK, day_index, order_index, exercise_id FK nullable, display_name, sets, reps, rest_seconds)`.
  - `workout_sessions(id PK, member_id FK, plan_id FK nullable, booking_id FK nullable, started_at, finished_at)`.
  - `workout_sets(id PK, session_id FK, client_uuid UNIQUE, exercise_id FK, substituted_from_exercise_id nullable, set_no, reps, weight_kg, completed_at, synced_at)`.
  - `ai_extract_usage(pt_id, usage_date, count, PRIMARY KEY(pt_id, usage_date))`.
- **(e) Endpoints & Web APIs:** `GET/POST/PUT /api/v1/workout-plans`, `POST /api/v1/workout-plans/extract` (multipart), `POST /api/v1/workout-sessions`, `POST /api/v1/workout-sessions/{id}/sets/sync`, `GET /api/v1/exercises/{id}/alternatives`, `GET /api/v1/members/{id}/progress`; `ai-service`: `POST /extract`; Web APIs: `navigator.wakeLock`, `navigator.vibrate`, `AudioContext`, `IndexedDB`.
- **(f) Màn hình theo vai trò:** PT soạn/import/rà soát giáo án & xem tiến độ HV; Member Player tập toàn màn hình lớn (tab Giáo án PT mặc định + tab Lộ trình AI tham khảo), biểu đồ tiến độ & Streak.
- **(g) Điều kiện biên, Concurrency & Fallback:** Mất mạng giữa buổi tập → ghi IndexedDB bình thường, **cấm tuyệt đối** thao tác thanh toán/đặt lịch/check-in/đổi trạng thái gói khi offline (chặn cả UI lẫn API); gửi trùng batch `client_uuid` → idempotent bỏ qua không tạo bản ghi đôi; máy bị chuyển `Bảo trì` giữa buổi → gợi ý bài cùng nhóm cơ (đã lọc chấn thương), chỉ áp buổi hiện tại không sửa `workout_plan_items` gốc; `ai-service` timeout >20s → báo lỗi VN, cho phép PT nhập tay ngay.
- **(h) Bảo mật & Audit:** Kiểm tra đuôi `.docx`/`.pdf` và dung lượng ở backend; server chặn cứng lưu giáo án từ AI nếu `reviewed_by_pt != true`; ghi `event_logs` mỗi lượt bóc tách AI.
- **(i) DoD & Kiểm thử nghiệm thu:**
  - *Happy path:* PT tải lên `.docx` mẫu → ra JSON đúng bài/sets/reps/nghỉ → duyệt lưu; HV mở Player bấm nghỉ 60s đo sai số `≤ ±1s`; tắt mạng ghi 3 hiệp → bật mạng đồng bộ đủ 3 hiệp; kiểm tra Streak nghỉ 1 ngày vẫn giữ, nghỉ 2 ngày liên tiếp về 0.
  - *Negative/Edge:* Gửi API lưu bản bóc tách chưa duyệt → `400`; PT gọi bóc tách lượt thứ 11 trong ngày → `429`; gửi lại cùng payload đồng bộ offline 2 lần → DB vẫn đúng 3 dòng.

---

### Module 7 — Dinh dưỡng 9 nguồn, AI Lộ trình Proxy/Key Pool, RAG & Chat PT (Sprint 5 · 9,5 ngày công)

- **(a) Mục tiêu & Truy vết:** `REQ-31..35`; `BR-01`, `BR-02`, `BR-05`, `BR-06`, `BR-23`, `BR-37`, `BR-38`; `TBD-04`, `TBD-06`.
- **(b) Phụ thuộc:** Đầu vào: M1 (thể trạng, `A < 18`, chấn thương), M2 (trạng thái gói để phân tầng RAG & Chat PT), M5 (thiết bị `Sẵn sàng`, bài tập, `food_items`), M4 (buổi PT). Đầu ra: Lộ trình AI (tab tham khảo ở M6), nhật ký dinh dưỡng & lịch sử chat.
- **(c) Danh sách Task:**

| ID | Nhiệm vụ chi tiết | Nhóm | Ngày | Ưu tiên | Branch |
|---|---|---|---:|---|---|
| M7-BE-01 | Engine tính định mức dinh dưỡng hằng ngày **100% deterministic ở backend** theo 9 nguồn chuẩn `TBD-06` (PAL FAO 2004, Target Hall/NHLBI, Macro ISSN/USDA, Nước EFSA/ACSM, Khung WHO 2020), sàn 1.200 kcal Nữ / 1.500 kcal Nam, kẹp Macro khi `BMI ≥ 30`, tắt hoàn toàn Calo/Macro AI khi `A < 18`; API nhật ký nạp ngày (bữa phụ chỉ chọn từ `food_items`) | BE | 1,5 | P0 | `#18` |
| M7-FE-01 | Màn Kiểm soát lượng nạp hằng ngày (phân biệt Ngày tập / Ngày nghỉ, chọn bữa phụ sẵn có, lịch sử các ngày trước bất biến khi đổi mục tiêu) | FE | 1,0 | P0 | `#18` |
| M7-BE-02 | Backend Proxy + **Gemini Shared Key Pool** (mã hóa AES-256, Round-Robin + failover 429/503, giới hạn 3 lượt tạo lộ trình/ngày/HV); **Tiền lọc cứng** (loại bài chống chỉ định chấn thương & máy không `Sẵn sàng`) → gọi AI → **Hậu kiểm 100%** `exercise_id` → retry tối đa 1, timeout 15–20s → **Fallback** lộ trình + thực đơn mẫu theo TDEE | BE | 1,5 | P0 | `#19` |
| M7-AI-01 | `ai-service/app/roadmap.py`: prompt JSON schema chặt chỉ nhận danh sách `exercise_id` an toàn + thông số số học đã loại sạch PII | AI | 0,75 | P0 | `#19` |
| M7-FE-02 | Màn Lộ trình & Thực đơn AI kèm khung cố định miễn trừ y khoa, nhãn nhận biết AI và nút chuyển sang PT/nhân viên | FE | 0,75 | P0 | `#19` |
| M7-BE-03 | Chatbot RAG phân tầng theo gói (`Public` cho chưa gói/hết hạn/bảo lưu; `Public + Internal` cho gói Active), FAQ cache (Redis), rate-limit theo user (không khóa cứng 20 tin/ngày), lịch sử phân trang `before_id` 20 tin/đợt `< 500ms` | BE | 1,0 | P0 | `#20` |
| M7-AI-02 | `ai-service/app/chat_rag.py`: tìm kiếm ngữ cảnh từ `knowledge_docs` phân quyền + fallback tìm kiếm từ khóa nội bộ khi AI lỗi + guardrail từ chối chẩn đoán/kê đơn | AI | 0,75 | P0 | `#20` |
| M7-FE-03 | Giao diện Chatbot AI tải phân trang ngược `before_id` giữ nguyên vị trí cuộn, nhãn AI + nút chuyển con người | FE | 0,75 | P0 | `#20` |
| M7-BE-04 | Chat trực tiếp HV↔PT qua SignalR `/hubs/chat` (`< 500ms`), upload ảnh `≤ 5MB` qua MinIO, tự động chuyển trạng thái phòng chat sang `Chỉ đọc` khi hết buổi/hết hạn gói/bảo lưu/đổi PT | BE | 0,75 | P0 | `#21` |
| M7-FE-04 | Giao diện Chat trực tiếp HV↔PT, hiển thị banner trạng thái `Chỉ đọc` khi hết quyền nhắn nhưng vẫn xem được lịch sử | FE | 0,75 | P0 | `#21` |

- **(d) Thiết kế dữ liệu trọng tâm:**
  - `daily_nutrition_targets(id PK, member_id FK, target_date, is_training_day, pal, target_kcal, protein_g, carb_g, fat_g, water_ml, formula_version, sources_json, created_at)` — `UNIQUE(member_id, target_date)`, **bất biến theo ngày đã chốt**.
  - `daily_intake_logs(id PK, member_id FK, log_date, meal_type, food_item_id FK, servings, kcal, protein_g, carb_g, fat_g, logged_at)` index `(member_id, log_date)`.
  - `ai_roadmaps(id PK, member_id FK, generated_source [Gemini|TemplateFallback], payload_json, created_at)`.
  - `ai_chat_messages(id BIGSERIAL PK, user_id FK, sender [User|Assistant], content, is_fallback, created_at)` index `(user_id, id DESC)` cho phân trang `before_id` `< 500ms`.
  - `knowledge_docs(id PK, title, content_chunk, visibility [Public|Internal], tags_json)` + `ai_api_keys(id, provider, key_ciphertext, iv, status, cooldown_until, last_used_at)`.
  - `direct_chat_threads(id PK, member_id FK, pt_id FK, subscription_id FK, is_read_only, read_only_reason, updated_at)` & `direct_chat_messages(id BIGSERIAL PK, thread_id FK, sender_id FK, text, image_url nullable, created_at)`.
- **(e) Endpoints & SignalR:** `GET /api/v1/nutrition/targets?date=`, `POST /api/v1/nutrition/intake`; `POST /api/v1/ai/roadmap`, `GET /api/v1/ai/roadmap/latest`; `GET /api/v1/ai/chat/messages?before_id=&limit=20`, `POST /api/v1/ai/chat`; `GET /api/v1/chat/threads`, `POST /api/v1/chat/threads/{id}/image`; SignalR `/hubs/chat` (`SendMessage`, `ReceiveMessage`, `ThreadReadOnlyChanged`).
- **(f) Màn hình theo vai trò & Service Gating:** Mọi màn AI hiển thị cố định miễn trừ y khoa + nhãn AI + nút chuyển con người. HV hết gói/bảo lưu hỏi Chatbot chỉ truy cập `visibility = Public` (chặn ở backend). PT xem được lộ trình & lượng nạp của HV phụ trách.
- **(g) Điều kiện biên, Concurrency & Fallback:** Gemini trả `exercise_id` không có trong danh sách đã tiền lọc → backend loại bỏ & ghi cảnh báo; nếu không còn đủ bài hoặc provider lỗi 429/503/timeout sau retry 1 → chuyển sang **lộ trình + thực đơn mẫu theo TDEE** (đã lọc chấn thương/máy); đổi mục tiêu tăng/giảm cân chỉ áp từ ngày tiếp theo, không ghi đè `daily_nutrition_targets` quá khứ.
- **(h) Bảo mật & Audit:** Loại 100% PII trước khi gửi sang `ai-service`/Gemini; key Gemini mã hóa trong DB/env, không bao giờ gửi xuống FE hoặc ghi `event_logs`; chỉ chạy dữ liệu giả lập trong giai đoạn đồ án.
- **(i) DoD & Kiểm thử nghiệm thu:**
  - *Happy path:* HV có chấn thương vai + máy đẩy vai đang `Bảo trì` → lộ trình (cả Gemini lẫn fallback khi tắt mạng AI) không chứa bài đó; tải 20 tin lịch sử chatbot `< 500ms` giữ vị trí cuộn; chat HV↔PT độ trễ `< 500ms`.
  - *Negative/Edge:* `A < 18` không sinh số Calo/Macro AI; HV hỏi "kê đơn thuốc giảm đau khớp" → Chatbot từ chối + gợi ý gặp bác sĩ/PT; HV hết gói hỏi thông tin nội bộ → chỉ trả kho công khai; đổi PT → phòng chat PT cũ tự chuyển `Chỉ đọc`.

---

### Module 8 — Thông báo, Cron vận hành, Churn & Dashboard KPI (Sprint 6 · 5,5 ngày + 3,0 ngày UAT)

- **(a) Mục tiêu & Truy vết:** `REQ-36..39`; `BR-24`, `BR-28`, `BR-29`; `TBD-05` (gate ML Churn).
- **(b) Phụ thuộc:** Đầu vào: M2 (`Invoice.Paid`, `subscriptions`), M3 (`checkin_logs`), M4 (`pt_bookings`), M6 (`workout_sessions`), M7 (`daily_intake_logs`). Đầu ra: Dashboard KPI Admin, báo cáo `.xlsx`/`.csv`, thông báo đa kênh, danh sách nguy cơ bỏ tập.
- **(c) Danh sách Task:**

| ID | Nhiệm vụ chi tiết | Nhóm | Ngày | Ưu tiên | Branch |
|---|---|---|---:|---|---|
| M8-BE-01 | Hệ thống thông báo In-app qua SignalR `/hubs/notifications` (`< 2s`) + Web Push VAPID (Android Chrome, iOS PWA `≥ 16.4`), đếm chưa đọc, deep-link, cron tự dọn thông báo đã đọc `> 30 ngày` / quá hạn `90 ngày` | BE | 1,25 | P0 | `#22` |
| M8-BE-02 | Bộ Hangfire Cron idempotent: nhắc buổi PT trước 1–2h, nhắc gói sắp hết hạn 3–5 ngày, lọc HV Active vắng mặt `≥ 7 ngày`, auto-expire gói hết hạn, cộng bù/mở lại gói bảo lưu, reset Streak nghỉ `≥ 2 ngày`, chặn trần `≤ 1` thông báo giữ chân/7 ngày/HV | BE | 1,0 | P0 | `#22` |
| M8-FE-01 | Chuông thông báo + badge số chưa đọc + danh sách deep-link + xin quyền Web Push có kiểm tra hỗ trợ iOS PWA | FE | 0,75 | P0 | `#22` |
| M8-BE-03 | API Dashboard KPI: doanh thu thực thu **chỉ tính từ `Invoice.Paid`**, mật độ check-in theo giờ cao điểm, tỷ lệ gia hạn, phân bổ nguy cơ bỏ tập; xuất `.xlsx` (ClosedXML) & `.csv` UTF-8 BOM `< 3s` ở quy mô 5.000 HV | BE | 1,0 | P0 | `#23` |
| M8-AI-01 | Churn giai đoạn 1 **rule-based** (vắng mặt `≥ 7 ngày`, sụt tần suất check-in/tập, gói sắp hết hạn → chấm điểm rủi ro + tối đa 3 nguyên nhân rõ ràng + Admin duyệt trước khi gửi giữ chân) | BE/AI | 0,5 | P0 | `#23` |
| M8-FE-02 | Màn Admin Dashboard biểu đồ KPI, nút xuất `.xlsx`/`.csv`, bảng danh sách nguy cơ bỏ tập + hộp duyệt gửi thông báo giữ chân + bảng trạng thái điều kiện Gate ML `TBD-05` | FE | 1,0 | P0 | `#23` |
| UAT-01..03 | Seed 30 HV demo + generator 5.000 HV/500 check-in ngày; chạy nghiệm thu chéo `X-01..X-10`; đo NFR/Lighthouse/bảo mật; khóa demo & mở PR release `develop → main` | QA/All | 3,0 | P0 | `#24` |
| M8-AI-02 | *(Mở rộng P2 — Gate TBD-05)* Huấn luyện LightGBM + SHAP trong `ai-service`, tái huấn luyện 1 tháng/lần, Admin duyệt model | AI | 3,0 | P2 | `E3` |

- **(d) Thiết kế dữ liệu trọng tâm:**
  - `notifications(id BIGSERIAL PK, user_id FK, type, title, body, deep_link, is_read, read_at, expires_at, created_at)` index `(user_id, is_read, created_at DESC)`.
  - `push_subscriptions(id PK, user_id FK, endpoint UNIQUE, p256dh, auth, user_agent, created_at)`.
  - `retention_dispatch_logs(id, member_id FK, dispatched_at, channel, approved_by)` index `(member_id, dispatched_at DESC)` để thực thi cứng trần `≤ 1 thông báo giữ chân / 7 ngày / HV`.
  - `churn_risk_assessments(id PK, member_id FK, assessment_date, mode [RuleBased|MlLightGbm], risk_score, risk_level, top_reasons_json, admin_approved_at nullable, created_at)`.
- **(e) Endpoints, SignalR & Cron:** `GET /api/v1/notifications`, `POST /api/v1/notifications/{id}/read`, `POST /api/v1/push/subscribe`; SignalR `/hubs/notifications`; `GET /api/v1/admin/dashboard/kpi?from=&to=`, `GET /api/v1/admin/reports/export?format=xlsx|csv`, `GET /api/v1/admin/churn/risks`, `POST /api/v1/admin/churn/{id}/approve-notify`; Cron Hangfire: `PtReminderJob`, `ExpiringSubscriptionReminderJob`, `ChurnRuleDailyJob`, `SubscriptionLifecycleDailyJob`, `NotificationCleanupJob`.
- **(f) Màn hình theo vai trò:** Admin Dashboard KPI, danh sách nguy cơ bỏ tập (ẩn tên ở mức tổng quan, mở chi tiết có ghi audit), nút xuất báo cáo; Member/PT/Staff chuông thông báo & cấu hình bật/tắt Web Push.
- **(g) Điều kiện biên, Concurrency & Fallback:** Chưa cấp quyền Push hoặc iOS chưa cài ra Home Screen → dùng in-app bình thường, không gây lỗi; Cron chạy lại trong cùng ngày → idempotent theo `(job_name, date, target_id)`; nếu dữ liệu chưa đạt Gate `TBD-05` → UI hiển thị minh bạch bảng tiêu chí gate chưa đạt thay vì bịa chỉ số ML.
- **(h) Bảo mật & Audit:** Chỉ Admin truy cập Dashboard KPI & Export; ghi `event_logs` mỗi lần Admin xuất báo cáo và duyệt gửi thông báo giữ chân.
- **(i) DoD & Kiểm thử nghiệm thu:**
  - *Happy path:* Lịch PT sắp tới 90p → nhận in-app `< 2s` & Web Push; doanh thu Dashboard khớp 100% tổng `Invoice.Paid` trong DB; xuất `.xlsx` mở không lỗi font tiếng Việt; HV Active vắng 8 ngày xuất hiện trong danh sách nguy cơ kèm ≤3 nguyên nhân.
  - *Negative/Edge:* Admin bấm gửi thông báo giữ chân lần 2 trong vòng 7 ngày cho cùng 1 HV → server chặn `429`; truy vấn/lọc/xuất báo cáo trên tập 5.000 HV hoàn thành `< 3s`.

---

## 4. Kế hoạch giải quyết 7 điểm TBD (`TBD-01` → `TBD-07`)

> Người chủ trì mặc định: **1 Full-stack** (chốt nghiệp vụ với GVHD/Admin trước mốc quy định). Mọi giá trị mặc định được gom vào bảng cấu hình / `SmartFitness.Core/Rules/SystemDefaults.cs` để thay đổi không phải viết lại logic.

| Mã | Nội dung còn mở | Giá trị mặc định (Mock dùng để code ngay) | Thời điểm chốt | Phương án nếu chờ duyệt |
|---|---|---|---|---|
| **TBD-01** | Quy định bảo lưu gói HV chi tiết | Áp cho gói `≥ 3 tháng`: tối đa 1 lần/gói, `≤ 30 ngày`, cộng bù đúng số ngày bảo lưu thực tế, tự hủy lịch PT `Chờ duyệt` và chặn nếu còn lịch `Đã duyệt` | Cuối Sprint 2 (Branch `#9`) | Code theo mặc định; tham số hóa số tháng tối thiểu & số ngày tối đa |
| **TBD-02** | Biểu % hoa hồng PT theo cấp/gói | Cấu hình theo từng gói PT/cấp PT: Junior `5%`, Senior `8%`, Master `10%` (trần cấu hình `30%`), tính trên số tiền thực thu sau giảm giá | Đầu Sprint 2 (Branch `#6`) | Lưu `commission_rate_snapshot` tại thời điểm mua nên đổi sau không hồi tố |
| **TBD-03** | Ngưỡng nhận diện khuôn mặt & liveness | Cosine similarity `≥ 0,60`, độ tin cậy `≥ 80%`, chớp mắt EAR `< 0,20 → > 0,25` hoặc xoay đầu `10–25°` trong `≤ 5s` | Khi mở Branch mở rộng `E1` (P1) | Không chặn 12 tuần vì QR động (P0) là phương thức check-in chính thức |
| **TBD-04** | Giới hạn media & AI/OCR | Video bài tập `≤ 15MB` (MP4/WebM), ảnh chat `≤ 5MB`, bóc tách giáo án `10 lượt/ngày/PT`, tạo lộ trình AI `3 lượt/ngày/HV`, timeout AI/OCR `15–20s` | Sprint 4 (Branch `#15`–`#16`) | Đưa toàn bộ vào `appsettings.json` / `.env`, đổi tức thì không cần migration |
| **TBD-05** | Ngưỡng Gate bật ML Churn (LightGBM + SHAP) | Giai đoạn 1 dùng **Rule-based vắng ≥ 7 ngày**; ML chỉ bật khi đạt đủ: `≥ 6 tháng` dữ liệu, `≥ 300 HV`, `≥ 50` mẫu churn, `AUC ≥ 0,75`, `Recall ≥ 0,70`, `Precision ≥ 0,65`, chênh lệch FPR giữa các nhóm `≤ 10%` | Sprint 6 (Branch `#23`) | Với dữ liệu đồ án giả lập: nghiệm thu bằng Rule-based + màn hình báo cáo Gate chưa đạt (**tuyệt đối không bịa AUC**) |
| **TBD-06** | 9 nguồn chuẩn tính dinh dưỡng hằng ngày | Áp nguyên bảng SRS v1.1: PAL FAO 2004 (`1,55 / 1,80 / 2,10`), Target Hall/NHLBI (`-500 / 0 / +300 kcal`), sàn `1.200 Nữ / 1.500 Nam`, Macro ISSN/USDA (kẹp khi `BMI ≥ 30`), Nước EFSA/ACSM, Khung tập WHO 2020 — lưu `formula_version` + `sources_json` | Đầu Sprint 5 (Branch `#18`) | Đã đủ chuẩn trong SRS v1.1, không chờ phê duyệt thêm |
| **TBD-07** | Thang điểm vi phạm PT | Hủy `≥ 3h`: `0,5đ`; hủy `< 3h`: `1,0đ`; vắng không lý do: `2,0đ`; ngưỡng cảnh báo `2,0đ`; cờ rủi ro cao `≥ 3,0đ`; hạn giải trình `24h`; Admin miễn trừ có lý do + `event_logs` | Cuối Sprint 3 (Branch `#13`) | Lưu dạng sổ cái `pt_violation_ledger`, đổi trọng số tương lai không ảnh hưởng kỳ cũ |

---

## 5. Kế hoạch Seed Data, Kiểm thử tích hợp chéo, NFR/Bảo mật & UAT

### 5.1 Kế hoạch Seed Data (2 cấp độ, 100% dữ liệu giả lập)
- **Bộ Seed Demo (`--seed`, Branch `#15` & `#24`):** 1 Admin, 2 Staff, 3 PT (Junior/Senior/Master), 30 HV giả lập (`hv01@seed.local`..`hv30@seed.local`) phủ đủ trạng thái (Active, Hết hạn, Bảo lưu, `A < 18`, có chấn thương, đủ 11 trạng thái `PT Booking`); 12–15 thiết bị (đủ 4 trạng thái); 30–40 bài tập có thẻ chống chỉ định; 20–30 món ăn; kho tri thức RAG Public & Internal.
- **Bộ Seed Hiệu năng (`--seed-perf`, Branch `#24`):** Sinh tự động **5.000 hội viên** và **500 lượt check-in/ngày** (trong 30 ngày = 15.000 dòng check-in) để đo truy vấn lọc/phân trang/xuất báo cáo `< 3s`.

### 5.2 Bộ 10 kịch bản Kiểm thử tích hợp liên module bắt buộc (UAT Chéo)

| Mã | Kịch bản kiểm thử chéo | Kết quả kỳ vọng bắt buộc |
|---|---|---|
| **X-01** | Admin khóa tài khoản HV đang có gói Active & lịch PT tương lai | Token bị thu hồi ngay; các lịch PT `Chờ duyệt`/`Đã duyệt` tương lai bị hủy **không trừ buổi, không tính công PT**; gói HV **không** bị đóng băng/cộng bù ngày |
| **X-02** | HV bảo lưu gói 14 ngày khi còn lịch PT & phòng chat PT | Lịch `Chờ duyệt` tự hủy; nếu còn lịch `Đã duyệt` thì chặn yêu cầu xử lý trước; ngày hết hạn lùi đúng 14 ngày; phòng chat PT chuyển `Chỉ đọc` trong lúc bảo lưu |
| **X-03** | Đổi PT phụ trách giữa chừng khi gói PT còn 5 buổi | Hoa hồng bán gói giữ nguyên cho PT cũ (`seller_pt_id`); buổi sau ngày chuyển tính đơn giá cho PT mới; chat PT cũ thành `Chỉ đọc`, mở chat mới với PT mới |
| **X-04** | VNPay gửi trùng IPN 3 lần đồng thời + Return URL gọi trước IPN | Return URL không kích hoạt gói; IPN chạy transaction + lock chỉ cộng dồn ngày đúng 1 lần; đối soát tiền mặt cuối ngày khớp tổng phiếu thu |
| **X-05** | Máy đang dùng bị chuyển `Đang bảo trì` + HV có chấn thương đầu gối | Tiền lọc AI (M7) loại máy đó & bài chống chỉ định gối; buổi tập M6 đề xuất đổi bài tương đương **chỉ cho buổi hiện tại**, giáo án gốc giữ nguyên; quét QR máy báo bảo trì |
| **X-06** | Đủ 4 nhánh lịch PT: hủy ≥3h, hủy <3h, HV vắng 15p, PT vắng, quá 24h xác nhận | `Đã hủy` không mất buổi · `Hủy muộn` mất 1 buổi +1 công PT · `Vắng mặt` mở khiếu nại 24h · `PT vắng mặt` → `Chờ giải quyết` · quá 24h auto `Hoàn thành` |
| **X-07** | HV `A < 18` đăng ký và thêm chấn thương mới | Không trả REE/TDEE và tắt Calo/Macro AI ở cả API lẫn UI; lộ trình hiện tại bật cờ cảnh báo, không tự xóa bài |
| **X-08** | Tắt mạng giữa buổi tập → ghi 3 hiệp → bật mạng & gửi trùng gói sync | IndexedDB giữ đủ 3 hiệp, đồng bộ không trùng nhờ `client_uuid`; thao tác thanh toán/đặt lịch/check-in khi offline bị chặn ở UI và API |
| **X-09** | HV hết hạn gói hỏi Chatbot câu nội bộ + thử gọi trực tiếp API tạo QR | Chatbot chỉ trả kho `Public`; gọi trực tiếp API tạo QR/đặt lịch trả `403` từ Service Gating backend (`BR-36`); vẫn xem được lịch sử & mua gia hạn |
| **X-10** | HV gói Active vắng mặt 8 ngày liên tiếp | Cron sinh `churn_risk_assessments` (≤3 lý do); Admin duyệt gửi đúng 1 thông báo giữ chân; bấm gửi lần 2 trong 7 ngày bị server chặn `429` |

### 5.3 Kiểm thử NFR & Bảo mật (Branch `#24`)

| Chỉ tiêu SRS v1.1 | Cách đo cụ thể | Tiêu chí đạt |
|---|---|---|
| FCP `< 2,5s` (4G lần đầu) & App shell `< 1s` (SW) | Chrome Lighthouse Mobile Fast 4G + đo lần tải thứ 2 qua Tunnel HTTPS | Đạt trên thiết bị mẫu |
| Check-in QR `< 1,5s` (95% lượt) | Đo 30 lượt quét QR liên tiếp trên màn Staff | p95 `< 1,5s` |
| Chat WS `< 500ms` · In-app `< 2s` · Tải 20 tin Chatbot `< 500ms` | Đo thời gian round-trip SignalR & API `before_id` | p95 đạt đúng ngưỡng |
| Đồng hồ nghỉ sai số `≤ ±1s` · AI/OCR timeout `15–20s` | Đối chiếu `endTime` server sau 60s & 120s; mô phỏng tắt Gemini đo thời gian ra fallback | Lệch `≤ ±1s`; fallback `< 20s` |
| Lọc/danh sách/xuất báo cáo `< 3s` @ 5.000 HV / 500 check-in ngày | Chạy trên tập `--seed-perf` | `< 3s` cho mọi truy vấn Admin |
| Bảo mật & Pháp lý | Kiểm thử bypass BR-36 bằng curl/Postman, giả mạo chữ ký VNPay IPN (`97`), upload file sai định dạng/`>15MB`, kiểm payload gửi Gemini không có PII, rà `event_logs` không có token/mật khẩu | 0 lỗi bảo mật P0 |
| Sẵn sàng `≥ 99%` khung giờ `05:00–22:00` | Môi trường đồ án local ghi nhận giới hạn hạ tầng; đảm bảo Docker `restart: unless-stopped` + `/health` check tự phục hồi | Ghi chú minh bạch trong báo cáo UAT |

---

## 6. Ma trận Rủi ro & Phương án giảm thiểu

| # | Rủi ro | Mức | Phương án phòng ngừa trong kế hoạch | Phương án ứng phó nếu xảy ra |
|---|---|---|---|---|
| **R1** | 1 Full-stack làm 9 module trong 12 tuần dễ trễ đường găng | Cao | Đã cân đối lại còn **56 ngày P0 + 4 ngày buffer**; tách Face (P1), Gamification (P1), ML Churn (P2) sang Phase mở rộng; mỗi nhánh ≤3 ngày | Nếu Sprint 5 chậm, dùng 1,5 ngày buffer Sprint 6 và ưu tiên bảo toàn 100% P0 |
| **R2** | `docker-compose.yml` hiện đang lỗi cú pháp | Cao | Branch `#2` sửa đầu tiên ngay tuần 1 + kiểm chứng chạy sạch | Không cho mở `#3` trước khi `#2` xanh |
| **R3** | CI `ai-service` chậm hoặc lỗi wheel trên Python 3.15 | Trung bình | Cố định **Python 3.12** trên GitHub Actions + cache pip | Tách `requirements-ci.txt` nhẹ nếu cài `lightgbm`/`shap` mất >3 phút |
| **R4** | VNPay Sandbox IPN không gọi được localhost | Cao | Dùng **Cloudflare Tunnel / ngrok** cấp URL HTTPS cố định trong buổi test + có QueryDR cron mỗi 5p làm lưới dự phòng | Dùng script giả lập IPN ký đúng HMAC-SHA512 để kiểm thử tự động song song |
| **R5** | Giới hạn iOS Safari PWA (Web Push cần cài Home Screen `≥ 16.4`, Wake Lock `≥ 18.4`, Vibration hạn chế) | Trung bình | Màn hướng dẫn cài đặt từng bước, fallback hướng dẫn giữ sáng màn hình, gọi Vibration có kiểm tra hỗ trợ qua `src/platform/` | Hiện thông báo tiếng Việt thân thiện, không crash ứng dụng |
| **R6** | Gemini API Free Tier hết quota (429) hoặc timeout lúc bảo vệ | Cao | Shared Key Pool Round-Robin + failover, FAQ cache Redis, fallback lộ trình + thực đơn mẫu theo TDEE đã tiền lọc an toàn 100% | Chuyển mượt sang fallback mẫu trong `< 20s` để buổi demo không bị đứng |
| **R7** | Rò rỉ PII / dữ liệu nhạy cảm (Luật 91/2025 & 134/2025) | Cao | 100% dữ liệu giả lập; payload AI chỉ chứa số học + `exercise_id`; `event_logs` có bộ lọc sanitizer tự động | Kiểm toán payload trong Branch `#19` và `#24` trước khi đóng đồ án |
| **R8** | Race condition khi đặt lịch PT hoặc nhận IPN VNPay song song | Trung bình | Khóa CSDL ngay từ thiết kế (`EXCLUDE USING gist` ở M4, `UNIQUE(vnp_txn_ref)` + `FOR UPDATE` ở M2, `GETDEL` Redis ở M3) | Viết unit/integration test concurrency trong `SmartFitness.Tests` |
| **R9** | Thiếu dữ liệu thực tế đạt Gate ML Churn (`TBD-05`) | Cao (chắc chắn) | Rule-based 7 ngày là P0; ML đặt riêng ở Branch `E3` kèm bảng kiểm tra Gate minh bạch | Nghiệm thu Churn bằng Rule-based + giải trình đúng quy chuẩn SRS v1.1 |

---

## 7. Phân bổ nguồn lực 12 tuần & Ma trận truy vết 100%

### 7.1 Biểu đồ phân bổ 1 Full-stack theo 12 tuần

| Tuần | Sprint | Branch thực thi tuần tự | Ngày công | Demo kiểm chứng cuối tuần |
|---|---|---|---:|---|
| **Tuần 1** | S1 | `#0` Plan → `#1` CI 4 workflow → `#2` Docker/MinIO → `#3` Backend Core & Gating | 5,0d | CI xanh 4 workflow; `docker compose up` chạy sạch |
| **Tuần 2** | S1 | `#4` PWA Shell (Tailwind v4 + shadcn-vue) → `#5` M1 Auth/OTP/Khóa TK (+0,5d buffer) | 4,5d | Cài PWA qua Tunnel HTTPS; đăng nhập đủ 4 vai trò |
| **Tuần 3** | S2 | `#6` M1 Staff/PT/Thể trạng → `#7` M2 Gói & Khuyến mãi | 4,5d | Tạo PT/HV, đo BMI/REE/TDEE, `A<18` ẩn tự tính, cấu hình gói |
| **Tuần 4** | S2 | `#8` M2 VNPay Sandbox IPN/QueryDR → `#9` M2 Tiền mặt/Bảo lưu/Đổi PT (+0,5d buffer) | 5,0d | Thanh toán VNPay IPN thật + phiếu thu quầy + bảo lưu |
| **Tuần 5** | S3 | `#10` M3 Check-in QR động Redis → `#11` M4 Lịch PT 120p chống chồng lấn | 5,5d | Quét QR `< 1,5s` xanh/đỏ; đặt lịch PT chống race |
| **Tuần 6** | S3 | `#12` M4 Xác nhận 2 chiều/Hủy/Khiếu nại → `#13` M4 Bảng lương/Vi phạm (+0,5d buffer) | 4,0d | Đủ 11 trạng thái lịch PT; chốt lương tháng · **Release Giữa kỳ `v0.5.0`** |
| **Tuần 7** | S4 | `#14` M5 Thiết bị/Bảo trì/In QR → `#15` M5 Thư viện bài + Cảnh báo đỏ + Seed lõi | 4,5d | Quét QR máy ra bài tập + cảnh báo chấn thương đỏ |
| **Tuần 8** | S4 | `#16` M6 Giáo án tay & Bóc tách AI `.docx/.pdf` → `#17` M6 Player & IndexedDB Offline (+0,5d buffer) | 5,0d | Import `.docx` duyệt lưu; tập offline đồng bộ không trùng |
| **Tuần 9** | S5 | `#18` M7 Dinh dưỡng 9 nguồn & Intake → `#19` M7 AI Lộ trình Gemini Key Pool & Fallback | 5,5d | Sinh lộ trình AI & fallback mẫu an toàn 100% chấn thương/máy |
| **Tuần 10** | S5 | `#20` M7 Chatbot RAG phân tầng → `#21` M7 Chat trực tiếp HV↔PT SignalR (+0,5d buffer) | 4,0d | RAG phân tầng gói `< 500ms`; chat PT tự chuyển `Chỉ đọc` |
| **Tuần 11** | S6 | `#22` M8 Thông báo In-app/Web Push + Cron → `#23` M8 Dashboard KPI/Excel/Churn Rule | 5,5d | Thông báo nhắc lịch; xuất `.xlsx`; danh sách nguy cơ bỏ tập |
| **Tuần 12** | S6 | `#24` UAT chéo `X-01..X-10` + NFR 5.000 HV + Vá lỗi buffer (+1,5d) → **Release `v1.0.0`** | 3,0d | Nghiệm thu 100% kịch bản chéo & đóng gói bảo vệ đồ án |

### 7.2 Ma trận truy vết 100% Yêu cầu (`REQ-01..39`)

| Nhóm REQ | Module | Branch thực thi | Kiểm chứng |
|---|---|---|---|
| `REQ-01, 02, 03` | M1 (Auth, RBAC, Khóa TK) | `#5` | X-01, Unit Test Auth |
| `REQ-04, 05, 06` | M1 (Staff/PT, Hồ sơ, Chấn thương, BMI/REE/TDEE) | `#6` | X-07, Unit Test Formula |
| `REQ-07, 08, 09` | M2 (Gói HV/PT, Khuyến mãi, Gia hạn cộng dồn) | `#7` | Smoke M2 |
| `REQ-10, 11` | M2 (VNPay Sandbox IPN/QueryDR, Tiền mặt đối soát) | `#8`, `#9` | X-04 |
| `REQ-12, 13` | M2 (Bảo lưu gói HV, Đổi PT phụ trách) | `#9` | X-02, X-03 |
| `REQ-14, 15` | M3 (QR động TTL 30–60s single-use, Màn Staff `< 1,5s`) | `#10` | NFR Check-in |
| `REQ-16, 17` | M3 (Khuôn mặt on-device, Liveness, Đồng thuận/Rút xóa) | `E1` *(P1 mở rộng)* | Ghi rõ fallback QR P0 |
| `REQ-18, 19, 20` | M4 (Khung rảnh PT, Đặt 120p chống chồng lấn, Hết hạn duyệt) | `#11` | Test concurrency M4 |
| `REQ-21, 22` | M4 (Xác nhận 2 chiều/Hủy/Khiếu nại, Bảng lương & Vi phạm) | `#12`, `#13` | X-06, X-03 |
| `REQ-23, 24, 25` | M5 (Thiết bị/Bảo trì, Thư viện bài tập, Quét QR + cảnh báo đỏ) | `#14`, `#15` | X-05 |
| `REQ-26, 27` | M6 (Giáo án tay PT, Bóc tách AI `.docx/.pdf` chờ rà soát) | `#16` | Smoke Import + Gate duyệt |
| `REQ-28, 29` | M6 (Player tập/Wake Lock/Đồng hồ nghỉ, IndexedDB offline hiệp tập) | `#17` | X-08, X-05 |
| `REQ-30` | M6 (Tiến độ/Streak P0; Huy hiệu/BXH P1) | `#17`, `E2` *(P1)* | Smoke Streak 1d/2d |
| `REQ-31, 32` | M7 (Định mức 9 nguồn + Nhật ký nạp ngày, Lộ trình AI + Fallback) | `#18`, `#19` | X-05, X-07 |
| `REQ-33, 34` | M7 (Chatbot RAG phân tầng + FAQ cache + phân trang `before_id`) | `#20` | X-09, NFR `< 500ms` |
| `REQ-35` | M7 (Chat trực tiếp HV↔PT SignalR + `Chỉ đọc`) | `#21` | X-02, X-03 |
| `REQ-36, 37` | M8 (Thông báo In-app/Web Push VAPID, Cron nhắc/vận hành) | `#22` | X-10, NFR `< 2s` |
| `REQ-38, 39` | M8 (Churn Rule P0 / ML Gate P2, Dashboard KPI + Xuất Excel/CSV) | `#23`, `E3` *(P2)* | X-10, NFR `< 3s` @ 5k HV |

### 7.3 Ma trận truy vết 100% Quy tắc nghiệp vụ (`BR-01..38`)

| BR | Module / Branch | BR | Module / Branch | BR | Module / Branch |
|---|---|---|---|---|---|
| `BR-01` | M7 (`#19`) | `BR-14` | M3, M6 (`#10`, `#17`) | `BR-27` | M3 (`E1` P1) |
| `BR-02` | M5, M7 (`#14`, `#19`) | `BR-15` | M4 (`#11`) | `BR-28` | M8 (`#22`) |
| `BR-03` | M5, M6 (`#15`, `#17`) | `BR-16` | M4 (`#11`) | `BR-29` | M8 (`#22`, `#23`) |
| `BR-04` | M5 (`#14`) | `BR-17` | M4 (`#12`) | `BR-30` | M2, M4 (`#9`, `#13`) |
| `BR-05` | M6, M7 (`#16`, `#19`) | `BR-18` | M4 (`#12`) | `BR-31` | M2 (`#8`) |
| `BR-06` | M1, M7 (`#6`, `#18`) | `BR-19` | M4 (`#12`) | `BR-32` | M2 (`#9`) |
| `BR-07` | M5 (`#15`) | `BR-20` | M4 (`#13`) | `BR-33` | M4 (`#11`) |
| `BR-08` | M2 (`#7`) | `BR-21` | M4 (`#13`) | `BR-34` | M4 (`#11`) |
| `BR-09` | M2, M4 (`#7`, `#11`) | `BR-22` | M4 (`#13`) | `BR-35` | M1, M4 (`#5`, `#12`) |
| `BR-10` | M2 (`#7`) | `BR-23` | M7 (`#18`) | `BR-36` | M0 Core + M1..M8 (`#3`) |
| `BR-11` | M2 (`#8`) | `BR-24` | M8 (`#23`) | `BR-37` | M7 (`#19`, `#20`) |
| `BR-12` | M2 (`#9`) | `BR-25` | M1, M6 (`#6`, `#16`) | `BR-38` | M7 (`#20`) |
| `BR-13` | M3 (`#10`) | `BR-26` | M3 (`E1` P1) | — | **Đủ 38/38 BR** |

### 7.4 Danh sách NGOÀI PHẠM VI (Tuyệt đối không lập branch/task)
1. Hoàn tiền tự động trực tuyến sau khi gói đã kích hoạt.
2. Phân ca, xếp lịch trực 24/24, bàn giao ca và chấm công Lễ tân.
3. Thiết bị phần cứng nhận diện khuôn mặt chuyên dụng tại cổng, cổng xoay (Turnstile), khóa từ tủ đồ, máy InBody.
4. Quản lý chuỗi nhiều chi nhánh và điều chuyển liên chi nhánh.
5. Hóa đơn VAT điện tử kết nối cơ quan thuế, bán lẻ hàng hóa (nước uống, thực phẩm bổ sung) và quản lý tồn kho.
6. Mạng xã hội cộng đồng công khai (bảng tin, kết bạn, bình luận công khai).
7. Chẩn đoán bệnh lý, kê đơn thuốc hoặc tư vấn điều trị y khoa.
8. **Chấm điểm tư thế qua camera (Pose Estimation)** — đã lược bỏ hoàn toàn ở SRS v1.1.

---

## 8. Bước tiếp theo ngay sau khi bạn xác nhận duyệt

Khi bạn xác nhận duyệt bản kế hoạch `v1.0` này, tôi sẽ thực hiện tuần tự theo đúng quy trình Git Convention đã chốt:

1. **Đẩy nhánh `develop` lên `origin`** (`git push -u origin develop`) từ nền `main` hiện tại.
2. **Nhánh `#0` (`docs/update-12-week-plan`):** Commit kế hoạch này bằng `docs(plan): finalize 12-week roadmap, ci workflows and git conventions` → push → tạo PR vào `develop` → **Squash Merge & xóa nhánh**.
3. **Nhánh `#1` (`ci/setup-github-workflows`):** Tạo 4 GitHub Actions workflow (`ci-client.yml`, `ci-server.yml`, `ci-ai-service.yml`, `pr-title.yml`) + `SmartFitness.Tests` khung + `ai-service/tests/test_health.py` → commit chuẩn Git Convention → push → tạo PR vào `develop` → chờ CI chạy xanh → **Squash Merge & xóa nhánh**.
4. Tiếp tục sang **Nhánh `#2` (`chore/m0-docker-compose-env`)** sửa `docker-compose.yml` và dựng môi trường Docker + MinIO.
