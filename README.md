# Smart Fitness

Hệ thống Quản lý Phòng Gym và Cá nhân hóa Lộ trình Tập luyện Tích hợp AI (mô hình 1 cơ sở, chi phí triển khai MVP 0 đồng với dữ liệu giả lập).

---

## 1. Kiến trúc 3 tầng (Monorepo)

| Thư mục | Công nghệ | Vai trò |
|---|---|---|
| `frontend/` | Vue 3.5 + TypeScript + Vite 8 (hướng tới Tailwind CSS v4, shadcn-vue, PWA, IndexedDB, SignalR) | Web/PWA hợp nhất 4 vai trò (Admin, Staff, PT, Member) |
| `backend/` | ASP.NET Core 10 LTS (`SmartFitness.Api`, `SmartFitness.Core`, `SmartFitness.Infra`, `SmartFitness.Tests`) | API lõi, RBAC, Service Gating, thanh toán VNPay, SignalR, Hangfire, Proxy AI |
| `ai-service/` | Python FastAPI (`app/`, `tests/`) | Dịch vụ AI/ML nội bộ (`/health`, bóc tách giáo án, lộ trình, RAG, churn) giao tiếp qua `X-Internal-Key` |
| `docs/` | Markdown | Tài liệu kế hoạch triển khai và quy ước dự án |

Hạ tầng cục bộ qua Docker Compose gồm **PostgreSQL 16**, **Redis 7** và **MinIO** (S3-compatible object storage).

---

## 2. Yêu cầu môi trường

- **.NET 10 SDK** (`10.0.x`)
- **Node.js 22** (kèm `npm`)
- **Python 3.12+** (đã tạo môi trường ảo `ai-service/venv`) — *lưu ý: CI chạy trên Python 3.12 để đảm bảo sẵn wheel cho `lightgbm`/`shap`*
- **Docker Desktop** (hỗ trợ `docker compose`)
- *(Tùy chọn khi kiểm thử trên điện thoại / VNPay IPN)*: **Cloudflare Tunnel (`cloudflared`)** hoặc **ngrok**

---

## 3. Cấu hình biến môi trường

Sao chép các file mẫu `.env.example` sang `.env` (không bao giờ commit file `.env` hoặc secrets thật — đã được chặn trong `.gitignore`):

```powershell
Copy-Item .env.example .env
Copy-Item backend\.env.example backend\.env
Copy-Item frontend\.env.example frontend\.env
Copy-Item ai-service\.env.example ai-service\.env
```

Cập nhật giá trị thực tế cục bộ khi cần (đặc biệt là `Jwt__SecretKey`, `AiService__InternalApiKey` khớp với `INTERNAL_API_KEY` của `ai-service`, thông tin VNPay Sandbox và SMTP/Mailtrap).

---

## 4. Khởi chạy hạ tầng bằng Docker Compose

Tại thư mục gốc repository:

```powershell
docker compose up -d
docker compose ps
```

Các dịch vụ mặc định:

| Dịch vụ | Container | Địa chỉ cục bộ | Ghi chú |
|---|---|---|---|
| PostgreSQL 16 | `smart_fitness_db` | `localhost:5432` | DB `smart_fitness`, múi giờ `Asia/Ho_Chi_Minh` |
| Redis 7 | `smart_fitness_redis` | `localhost:6379` | Cache, QR single-use, lock |
| MinIO API | `smart_fitness_minio` | `http://localhost:9000` | Endpoint S3-compatible |
| MinIO Console | `smart_fitness_minio` | `http://localhost:9001` | Đăng nhập mặc định: `minioadmin` / `minioadmin123` (chỉ dev) |

Để dừng hạ tầng:

```powershell
docker compose down
```

---

## 5. Khởi chạy 3 dịch vụ cục bộ

Mở 3 cửa sổ terminal tại thư mục gốc `Smart_Fitness`:

**Backend (`http://localhost:5006`):**
```powershell
dotnet run --project backend/SmartFitness.Api
```

**Frontend (Vite dev server):**
```powershell
cd frontend
npm run dev
```

**AI Service (`http://localhost:8000`):**
```powershell
cd ai-service
.\venv\Scripts\uvicorn.exe app.main:app --reload --port 8000
```

> Kiểm tra nhanh trạng thái `ai-service`: `http://localhost:8000/health`.

---

## 6. EF Core Migrations & Kiểm thử

### EF Core Migrations (từ thư mục gốc)
*(Áp dụng sau khi đã khởi tạo `SmartFitnessDbContext` ở nhánh M0 backend)*

```powershell
# Thêm migration mới (đặt tên theo mẫu M<module>_<MoTa>)
dotnet ef migrations add M0_InitialFoundation --project backend/SmartFitness.Infra --startup-project backend/SmartFitness.Api

# Cập nhật database
dotnet ef database update --project backend/SmartFitness.Infra --startup-project backend/SmartFitness.Api
```

### Bộ kiểm thử & Build giống CI

**Backend (.NET 10):**
```powershell
dotnet test backend/SmartFitness.slnx
```

**Frontend (Type Check & Production Build):**
```powershell
cd frontend
npx vue-tsc -b && npm run build
```
*(Trên Windows PowerShell 5.1, tách bằng `;` hoặc chạy từng lệnh: `npx vue-tsc -b; if ($LASTEXITCODE -eq 0) { npm run build }`.)*

**AI Service (pytest):**
```powershell
cd ai-service
.\venv\Scripts\python.exe -m pytest -v
```

---

## 7. Tạo HTTPS thật với Cloudflare Tunnel / ngrok

Trình duyệt di động yêu cầu **HTTPS hợp lệ** để kiểm thử:
- Cài đặt **PWA** trên Android/iOS (Service Worker, `beforeinstallprompt`)
- **Camera QR** (`getUserMedia`)
- **Web Push** (VAPID)
- Nhận **VNPay Sandbox IPN Webhook** từ internet về máy cục bộ

### Cách 1: Cloudflare Tunnel (`cloudflared`) — miễn phí, không giới hạn nhanh
```powershell
# Cài đặt (nếu chưa có): winget install --id Cloudflare.cloudflared

# Tunnel tạm thời tới Backend API (dùng URL nhận được làm VnPay__IpnUrl)
cloudflared tunnel --url http://localhost:5006

# Tunnel tạm thời tới Frontend dev server (dùng để mở & cài PWA trên điện thoại)
cloudflared tunnel --url http://localhost:5173
```

### Cách 2: ngrok
```powershell
# Cài đặt (nếu chưa có): winget install ngrok.ngrok
# Đăng ký token: ngrok config add-authtoken <YOUR_TOKEN>

# Mở tunnel HTTPS tới Backend hoặc Frontend
ngrok http 5006
# hoặc:
ngrok http 5173
```

### Lưu ý khi chạy qua Tunnel
1. Cập nhật `Cors__AllowedOrigins` trong `backend/.env` bao gồm URL HTTPS của tunnel Frontend.
2. Cập nhật `VnPay__IpnUrl` trong `backend/.env` thành `https://<your-tunnel-domain>/api/v1/payments/vnpay/ipn`.
3. Cập nhật `VITE_API_BASE_URL` và `VITE_SIGNALR_BASE_URL` trong `frontend/.env` nếu điện thoại cần gọi thẳng API qua tunnel Backend.
4. **Không** expose cổng PostgreSQL (`5432`), Redis (`6379`), MinIO (`9000`/`9001`) hay `ai-service` (`8000`) ra tunnel công khai.

---

## 8. Tài liệu kế hoạch & Quy trình Git Convention

- Xem chi tiết lộ trình 12 tuần, phạm vi module M0–M8 và kiến trúc CI/CD tại [docs/KE-HOACH-12-TUAN.md](docs/KE-HOACH-12-TUAN.md).

### Tóm tắt quy trình Git
- **`main`**: nhánh phát hành ổn định (chỉ nhận PR từ `develop` ở các mốc release; cấm commit trực tiếp).
- **`develop`**: nhánh tích hợp chính. Mọi nhánh làm việc tách từ `develop` theo mẫu `<type>/<scope>-<slug>` (ví dụ: `feat/m0-backend-core-gating`, `chore/m0-docker-compose-env`, `ci/setup-github-workflows`).
- **Commit & PR Title**: tuân thủ **Conventional Commits** (`<type>(<scope>): <mô tả <= 72 ký tự>`).
- **Merge strategy**: mọi PR vào `develop` dùng **Squash Merge** sau khi các workflow CI (`ci-client`, `ci-server`, `ci-ai-service`, `pr-title`) đều xanh.
