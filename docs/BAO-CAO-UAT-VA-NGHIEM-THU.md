# Báo cáo UAT và Nghiệm thu Hệ thống Smart Fitness

> **Phiên bản:** v1.0 — Nhánh `#24` (`feat/uat-seed-nfr-security`)  
> **Ngày thực hiện:** 22/12/2026 (`Asia/Ho_Chi_Minh`)  
> **Căn cứ:** SRS v1.1 (18/12/2026) & [Kế hoạch 12 tuần](KE-HOACH-12-TUAN.md) — `REQ-01..39`, `BR-01..38`, `TBD-01..07`, 10 kịch bản liên mô-đun `X-01..X-10`.

---

## 1. Tổng hợp 25 nhánh (`#0`–`#24`) và PR (`#1`–`#25`)

Toàn bộ các nhánh P0 được tích hợp theo quy trình **Squash Merge vào `develop`** với chuẩn Conventional Commits.

| # | Nhánh | PR | Commit trên `develop` | Nội dung chính | Trạng thái |
|---:|---|---:|---|---|---|
| 0 | `docs/update-12-week-plan` | `#1` | `f51b495` | Hoàn thiện kế hoạch 12 tuần, thiết kế CI & quy ước Git | Đã merge |
| 1 | `ci/setup-github-workflows` | `#2` | `b60b2f3` | 4 workflow GitHub Actions (client, server, ai-service, pr-title) | Đã merge |
| 2 | `chore/m0-docker-compose-env` | `#3` | `1e51847` | Sửa `docker-compose.yml`, bổ sung MinIO & hướng dẫn tunnel HTTPS | Đã merge |
| 3 | `feat/m0-backend-core-gating` | `#4` | `ed786f3` | Khung `DbContext`, `event_logs`, RBAC, Service Gating BR-36, Hangfire | Đã merge |
| 4 | `feat/m0-pwa-shell-ui` | `#5` | `75da8c1` | Vue Router, Pinia, Tailwind v4, shadcn-vue, PWA shell 4 vai trò | Đã merge |
| 5 | `feat/m1-auth-security` | `#6` | `dd7d3fa` | Xác thực JWT, xoay vòng refresh token, quên MK OTP, khóa TK | Đã merge |
| 6 | `feat/m1-staff-pt-body-metrics` | `#7` | `b2f3e4b` | Quản lý Staff/PT, chấn thương HV, snapshot BMI/REE/TDEE & cờ `A<18` | Đã merge |
| 7 | `feat/m2-plans-promotions` | `#8` | `295e197` | Gói hội viên, gói PT, khuyến mãi, gia hạn cộng dồn | Đã merge |
| 8 | `feat/m2-vnpay-ipn-sandbox` | `#9` | `78b6459` | Tích hợp VNPay Sandbox HMAC-SHA512, IPN idempotent, QueryDR | Đã merge |
| 9 | `feat/m2-cash-freeze-switch-pt` | `#10` | `a91ba22` | Phiếu thu tiền mặt đối soát ngày, bảo lưu gói HV, đổi PT phụ trách | Đã merge |
| 10 | `feat/m3-qr-dynamic-checkin` | `#11` | `9745043` | QR check-in động ký số single-use trên Redis | Đã merge |
| 11 | `feat/m4-pt-availability-booking` | `#12` | `c1f171b` | Khung rảnh tuần PT và đặt lịch 120 phút chống chồng lấn | Đã merge |
| 12 | `feat/m4-confirm-cancel-dispute` | `#13` | `9c1f78e` | Xác nhận 2 chiều, quy tắc hủy 3 giờ, khiếu nại vắng mặt | Đã merge |
| 13 | `feat/m4-payroll-violations` | `#14` | `b90b145` | Bảng lương PT theo tháng (snapshot), bù trừ kỳ sau, sổ vi phạm | Đã merge |
| 14 | `feat/m5-equipment-qr-maintenance` | `#15` | `50f6891` | Danh mục thiết bị 4 trạng thái, nhật ký bảo trì, in QR tĩnh | Đã merge |
| 15 | `feat/m5-exercise-library-seed` | `#16` | `c450996` | Thư viện bài tập, cảnh báo chấn thương, quét QR, seed danh mục lõi | Đã merge |
| 16 | `feat/m6-workout-plan-ai-extract` | `#17` | `8156667` | Giáo án tay và bóc tách DOCX/PDF qua AI bắt buộc PT rà soát | Đã merge |
| 17 | `feat/m6-workout-player-offline` | `#18` | `208f477` | Trình tập tương tác, đồng hồ nghỉ, đồng bộ ngoại tuyến IndexedDB | Đã merge |
| 18 | `feat/m7-nutrition-targets-intake` | `#19` | `39a0994` | Định mức dinh dưỡng 9 nguồn tất định và nhật ký nạp ngày | Đã merge |
| 19 | `feat/m7-ai-roadmap-keypool` | `#20` | `0fd14f8` | Gemini Key Pool proxy, tiền lọc chấn thương/thiết bị, fallback lộ trình | Đã merge |
| 20 | `feat/m7-chatbot-rag-tiered` | `#21` | `b99a21c` | Chatbot RAG phân tầng gói, FAQ cache, phân trang con trỏ `before_id` | Đã merge |
| 21 | `feat/m7-direct-chat-pt` | `#22` | `268c658` | Chat trực tiếp HV↔PT SignalR với vòng đời tự khóa chỉ đọc | Đã merge |
| 22 | `feat/m8-notifications-cron` | `#23` | `fbdc8de` | Thông báo In-app/Web Push VAPID và Hangfire cron bảo trì | Đã merge |
| 23 | `feat/m8-dashboard-churn-rule` | `#24` | `36eeec7` | Dashboard KPI Admin, xuất `.xlsx`/`.csv`, cảnh báo Churn rule-based | Đã merge |
| 24 | `feat/uat-seed-nfr-security` | `#25` | `0fbb07a` | Seeder demo 30 HV & perf 5.000 HV, UAT `X-01..X-10`, benchmark NFR, kiểm toán bảo mật, tối ưu lazy-loading frontend | Đã merge |
| 25 | `fix/m0-docker-minio-image` | `#27` | *(hotfix)* | Thay `minio/minio:latest` bằng `cgr.dev/chainguard/minio:latest`, tự nạp `.env` & fallback dev, kiểm chứng thực tế trên PostgreSQL 16 + Redis 7 + MinIO | Đã kiểm chứng |

---

## 2. Xác nhận truy vết 100% (`REQ-01..39`, `BR-01..38`, `TBD-01..07`)

### 2.1 Yêu cầu chức năng (`REQ-01..39`)
- **Phạm vi P0 hoàn tất (36/39 REQ):**
  - `REQ-01..06` (M1): Xác thực JWT/Refresh/OTP, khóa tài khoản, Staff/PT, hồ sơ thể trạng & chấn thương, BMI/REE/TDEE (`A<18`).
  - `REQ-07..13` (M2): Gói HV/PT, khuyến mãi, cộng dồn gia hạn, VNPay Sandbox (HMAC-SHA512, IPN idempotent, QueryDR), thu tiền mặt & đối soát, bảo lưu, đổi PT.
  - `REQ-14..15` (M3): QR check-in động TTL ngắn single-use trên Redis.
  - `REQ-18..22` (M4): Lịch rảnh PT, đặt cố định 120 phút chống chồng lấn, xác nhận 2 chiều/hủy 3h/tranh chấp, bảng lương snapshot & sổ vi phạm.
  - `REQ-23..25` (M5): Thiết bị 4 trạng thái, bảo trì, QR tĩnh, thư viện 35 bài tập, cảnh báo chấn thương, seed lõi.
  - `REQ-26..30` (M6): Giáo án tay + AI trích xuất DOCX/PDF chờ PT duyệt, Workout Player + đồng hồ nghỉ + IndexedDB offline sync, biểu đồ tiến độ & Streak.
  - `REQ-31..35` (M7): Dinh dưỡng 9 nguồn + nhật ký nạp, lộ trình AI qua Key Pool + tiền lọc & hậu kiểm, Chatbot RAG phân tầng + FAQ cache + cursor pagination, Chat HV↔PT SignalR.
  - `REQ-36..39` (M8): Thông báo In-app/Web Push + Hangfire cron, Churn rule-based + duyệt giữ chân (cooldown 7 ngày), Dashboard KPI + xuất `.xlsx`/`.csv`.
- **Hạng mục mở rộng P1/P2 tách riêng theo kế hoạch:**
  - `REQ-16, REQ-17` — Nhận diện khuôn mặt on-device & liveness (`E1`, **P1 mở rộng**, fallback chính thức là QR động P0).
  - `REQ-30` (phần huy hiệu/bảng xếp hạng) — Gamification (`E2`, **P1 mở rộng**).
  - `REQ-38` (phần mô hình LightGBM + SHAP) — ML Churn (`E3`, **P2** đặt dưới cổng kiểm định `TBD-05`; hiện vận hành minh bạch bằng Rule-based và màn hình kiểm tra tiêu chí Gate chưa đạt, **không bịa AUC**).
- **Ngoài phạm vi (loại bỏ hoàn toàn theo SRS v1.1):** **Pose Estimation** (chấm điểm tư thế qua camera) không được lập nhánh hay triển khai.

### 2.2 Quy tắc nghiệp vụ (`BR-01..38`)
- Đủ **38/38 BR** được truy vết xuyên suốt từ M0–M8 (nhánh `#0`–`#24`): riêng `BR-26, BR-27` thuộc phạm vi sinh trắc học mở rộng `E1` (P1); toàn bộ 36 BR còn lại đã được thực thi trong mã nguồn P0 và kiểm chứng bằng kiểm thử đơn vị/tích hợp (tổng cộng **237/237 test đạt**).

### 2.3 Giải quyết 7 điểm `TBD-01..07`
| TBD | Nội dung | Trạng thái nghiệm thu |
|---|---|---|
| `TBD-01` | Bảo lưu gói HV `≥ 3 tháng`, tối đa `1 lần / ≤ 30 ngày`, cộng bù ngày thực tế | Đã hiện thực & kiểm chứng qua `X-02` |
| `TBD-02` | Hoa hồng PT theo cấp (`Junior 5%`, `Senior 8%`, `Master 10%`, trần `30%`), snapshot | Đã hiện thực & kiểm chứng qua `X-03` và `DemoScenarioSeeder` |
| `TBD-03` | Ngưỡng nhận diện khuôn mặt & liveness EAR | Hoãn theo nhánh mở rộng `E1` (P1), không chặn nghiệm thu P0 |
| `TBD-04` | Giới hạn media & AI/OCR (`video ≤ 15MB`, `ảnh chat ≤ 5MB`, quota 10/3, timeout 15–20s) | Đã hiện thực & kiểm chứng qua `NfrAndSecurityAuditTests` |
| `TBD-05` | Cổng Gate bật ML Churn (`≥ 6 tháng`, `≥ 300 HV`, `≥ 50 churn`, `AUC ≥ 0,75`...) | Đã hiện thực bảng kiểm tra Gate minh bạch + Rule-based mặc định (`X-10`) |
| `TBD-06` | 9 nguồn chuẩn tính dinh dưỡng (FAO 2004, Hall/NHLBI, ISSN/USDA, EFSA/ACSM, WHO 2020) | Đã hiện thực tất định & kiểm chứng `A<18` qua `X-07` |
| `TBD-07` | Thang điểm vi phạm PT (`0,5 / 1,0 / 2,0`, hạn giải trình 24h, miễn trừ có audit) | Đã hiện thực & kiểm chứng qua `X-06` và `PayrollAndViolationTests` |

---

## 3. Kết quả kiểm thử nghiệm thu liên mô-đun (`X-01` → `X-10`)

Tệp kiểm thử: [`CrossModuleUatSuiteTests.cs`](../backend/SmartFitness.Tests/CrossModuleUatSuiteTests.cs) — gọi trực tiếp các service thật (`AuthService`, `MemberAccountService`, `PlanPromotionService`, `OrderPaymentService`, `CashPaymentService`, `SubscriptionActionService`, `CheckinService`, `PtBookingService`, `PayrollService`, `EquipmentService`, `ExerciseLibraryService`, `WorkoutPlanService`, `WorkoutSessionService`, `MemberProfileService`, `NutritionService`, `AiRoadmapService`, `AiChatbotService`, `DirectChatService`, `NotificationService`, `ChurnService`) trên EF Core InMemory DB; chỉ giả lập biên ngoài (HTTP/Gemini/Redis/SignalR/Email/Storage).

| Mã | Kịch bản kiểm thử | Kết quả |
|---|---|---|
| `X-01` | Khóa tài khoản HV tự động hủy lịch PT tương lai, hoàn buổi giữ, không tự bảo lưu gói, không trừ `UsedSessions` và chặn đăng nhập `403` | **Đạt** |
| `X-02` | Bảo lưu 14 ngày: chặn `409` khi có lịch `Approved`, hủy lịch `Pending`, chuyển chat sang `Chỉ đọc`; mở lại gia hạn đúng `ActualDays` & mở lại chat | **Đạt** |
| `X-03` | Đổi PT phụ trách: giữ nguyên hoa hồng bán cho `PT1` (`SellerPtId`), chuyển luồng chat cũ sang `Chỉ đọc`, mở luồng mới với `PT2`, tính lương tách bạch chính xác | **Đạt** |
| `X-04` | VNPay Return trước IPN không kích hoạt gói; IPN ký hợp lệ gửi 3 lần cho kết quả `00 → 02 → 02` (chỉ tạo 1 gói, `UsedCount = 1`); đối soát tiền mặt tách bạch VNPay | **Đạt** |
| `X-05` | Máy bảo trì & chấn thương `KNEE_INJURY`: bị loại ở tiền lọc lộ trình AI & hậu kiểm (`DroppedUnsafeExerciseCount = 1`); đổi bài tạm không sửa giáo án gốc; quét QR trả cảnh báo | **Đạt** |
| `X-06` | Vòng đời lịch PT: hủy sớm `≥ 3h` hoàn buổi, hủy muộn `< 3h` trừ 1 buổi, `MemberNoShow` tranh chấp được hoàn, `PtNoShow` ghi sổ vi phạm, job auto-complete 24h chốt buổi | **Đạt** |
| `X-07` | Hội viên dưới 18 tuổi (`A < 18`): không tính REE/TDEE, ẩn Calo/Macro ở dinh dưỡng & lộ trình AI; thêm chấn thương mới bật cờ cảnh báo nhưng giữ nguyên giáo án | **Đạt** |
| `X-08` | Đồng bộ ngoại tuyến 3 hiệp tập: tạo mới 3, gửi trùng bỏ qua 3 (`DuplicateSkipped`), xung đột `ForceOverwrite = false` không ghi đè ngầm, `ForceOverwrite = true` cập nhật | **Đạt** |
| `X-09` | Hội viên hết hạn: Chatbot RAG chỉ nhận tài liệu `Public`, `RequireActiveMembershipAttribute` trả `403`, vẫn xem được lịch sử check-in & tạo đơn gia hạn | **Đạt** |
| `X-10` | Hội viên Active vắng ≥ 8 ngày: Churn rule-based sinh tối đa 3 lý do, Admin duyệt gửi giữ chân 1 lần tạo thông báo & dispatch log, duyệt lại trong 7 ngày bị chặn `429` | **Đạt** |

**Tổng kết bộ kiểm thử backend (`Release`):** `237 / 237` test đạt (`0` thất bại, `0` cảnh báo biên dịch, thời gian chạy `6,10 giây`).

---

## 4. Kết quả Seeder, NFR & Kiểm toán Bảo mật

### 4.1 Bộ sinh dữ liệu (0 PII thật — 100% `*@seed.local`)
- **`DemoScenarioSeeder` (`--seed-demo`):** Đã kiểm chứng chạy **2 lần liên tiếp idempotent** trả về chính xác:
  - `1` Admin (`admin@seed.local` / `Admin@123456`)
  - `2` Staff (`staff01@seed.local`, `staff02@seed.local` / `Staff@123456`)
  - `3` PT (`pt.junior@seed.local` 5%, `pt.senior@seed.local` 8%, `pt.master@seed.local` 10% / `Pt@123456`, lịch rảnh T2–T7 `07:00–21:00`)
  - `4` gói HV (1/3/6/12 tháng), `2` gói PT (12/24 buổi), mã khuyến mãi `WELCOME10` (10%)
  - `30` hội viên giả (`hv01@seed.local`..`hv30@seed.local` / `Member@123456`) bao phủ đủ trạng thái: Active, Expired, Frozen (3m+ kèm `FreezeRecord`), Under-18, chấn thương (`KNEE_INJURY`, `LOWER_BACK`, `SHOULDER_IMPINGEMENT`), gói PT, lịch PT đa trạng thái, check-in, và nhóm ngừng hoạt động ≥ 9 ngày phục vụ Churn Rule Dashboard.
  - `14` thiết bị, `35` bài tập, `24` thực phẩm Việt Nam, `12` tài liệu RAG (`6 Public` + `6 Internal`).
- **`PerfBenchmarkSeeder` (`--seed-perf`):** Sinh theo lô (`AutoDetectChangesEnabled = false`, dùng chung 1 BCrypt hash tính sẵn) mặc định `5.000` hội viên (`perfXXXX@seed.local`), `5.000` hóa đơn đã thanh toán và `15.000` check-in (`500/ngày × 30 ngày`).

### 4.2 Chỉ số NFR đo thực tế (`NfrAndSecurityAuditTests`)
*Ghi chú: đo trên EF Core InMemory DB (.NET 10 Release) — cần đo bổ sung trên PostgreSQL 16 thực khi chạy Docker để kiểm tra kế hoạch chỉ mục SQL.*

| Hạng mục NFR | Ngưỡng mục tiêu | Thực đo | Trạng thái |
|---|---:|---:|---|
| Nạp dữ liệu `PerfBenchmarkSeeder` (5.000 HV, 15.000 check-in, 5.000 hóa đơn) | — | **1.784 ms** | Đạt |
| `MemberAccountService.ListMembersAsync` (`search='perf49'`, trang 1/20, 100 kết quả) | `< 3.000 ms` | **28 ms** | Đạt |
| `AdminDashboardService.GetKpiAsync` (cửa sổ 30 ngày, 15.000 check-in, 5.000 HĐ, 2.500.000.000 VNĐ) | `< 3.000 ms` | **85 ms** | Đạt |
| `AdminDashboardService.ExportReportAsync("xlsx")` (`5.076 bytes`) | `< 3.000 ms` | **321 ms** | Đạt |
| `AdminDashboardService.ExportReportAsync("csv")` (`3.103 bytes`) | `< 3.000 ms` | **260 ms** | Đạt |
| `AiChatbotService.GetMessagesAsync` (`beforeId=181`, `limit=20` trên 200 tin) | `< 500 ms` | **125 ms** | Đạt |

### 4.3 Tối ưu FCP Frontend (Lazy-loading route trong `frontend/src/router/index.ts`)
Toàn bộ view mô-đun và layout vai trò đã được chuyển sang dynamic import `() => import(...)`:

| Chỉ số Vite build (`npm run build`) | Trước lazy-loading | Sau lazy-loading | Thay đổi |
|---|---:|---:|---:|
| Entry JS bundle (`dist/assets/index-*.js`, raw) | **855,00 kB** | **133,08 kB** | **−84,4%** |
| Entry JS bundle (gzip) | **224,86 kB** | **51,09 kB** | **−77,3%** |
| Cảnh báo chunk > 500 kB | Có (1 cảnh báo) | **Không (0 cảnh báo)** | Đã xử lý triệt để |
| PWA artifacts | `sw.js`, `manifest.webmanifest`, `workbox-*.js` | `sw.js`, `manifest.webmanifest`, `workbox-*.js` (`precache 113 entries`) | Đạt |

### 4.4 Kiểm toán bảo mật
- **BR-36 Service Gating:** `RequireActiveMembershipAttribute` trả đúng `403` JSON cho hội viên `None`, `Expired` và `Frozen`.
- **VNPay IPN Integrity:** IPN bị giả mạo chữ ký trả `RspCode = "97"` và giữ nguyên hóa đơn `Pending`.
- **Upload Validation:** Tệp video bài tập giả mạo magic bytes bị từ chối `400`, vượt `15 MB` bị từ chối `413`; tệp ảnh chat giả mạo magic bytes bị từ chối `400`, vượt `5 MB` bị từ chối `413`.
- **Quét `event_logs` không lộ bí mật:** Chạy trọn luồng `Register → Login → ForgotPassword → ResetPassword → AddAiKey → Checkin → Export` rồi quét toàn bộ `7` dòng `event_logs` ghi nhận: **0** mật khẩu thô, **0** mã OTP thô, **0** JWT/refresh token thô, **0** khóa Gemini API thô xuất hiện trong `metadata_json`.
- **Zero real PII:** Kiểm tra toàn bộ email trong `DemoScenarioSeeder` đều kết thúc bằng `@seed.local`.

---

## 5. Giới hạn học thuật & lưu ý trung thực khi nghiệm thu

1. **Kiểm chứng thực tế trên cụm Docker (PostgreSQL 16 + Redis 7 + Chainguard MinIO):** Đã chạy `docker compose up -d` đạt `healthy` cả 3 container (`smart_fitness_db`, `smart_fitness_redis`, `smart_fitness_minio`), áp dụng sạch toàn bộ **19/19 EF Core Migrations** (bao gồm `btree_gist` `EXCLUDE USING gist`), cài đặt schema `hangfire` và chạy `DemoScenarioSeeder` (`--seed-demo`) nạp đủ 36 tài khoản, 14 thiết bị, 35 bài tập, 24 thực phẩm, 12 tài liệu RAG, 38 gói và 13 lịch PT không lỗi.
2. **Cam kết SLA uptime 99% (`05:00–22:00`):** Không thể đo kiểm định lượng trên máy phát triển cục bộ (cần môi trường cloud/staging chạy liên tục nhiều tuần kèm giám sát uptime).
3. **Khóa dịch vụ bên ngoài (`Web Push VAPID`, `Gemini API`, `VNPay Sandbox`):** Cần cấu hình thực trong `.env` / `appsettings.Development.json` của người demo; khi thiếu khóa, hệ thống kích hoạt chế độ fallback an toàn (in-app notification, roadmap template TDEE) mà không phát sinh lỗi sập dịch vụ.
4. **Đo Lighthouse thực tế & độ trễ webcam check-in `< 1,5s`:** Chỉ có thể đo chính xác trên thiết bị phần cứng trình diễn thực (laptop/điện thoại qua HTTPS Tunnel) sau khi khởi động backend và frontend.

---

## 6. Hướng dẫn khởi chạy nhanh 4 lệnh khi mở Docker Desktop

```powershell
# 1. Khởi động PostgreSQL 16, Redis 7 và MinIO
docker compose up -d

# 2. Cập nhật schema CSDL (EF Core Migrations)
dotnet ef database update --project backend/SmartFitness.Infra --startup-project backend/SmartFitness.Api

# 3. Nạp dữ liệu kịch bản demo đầy đủ (idempotent, 30 HV, 14 máy, 35 bài tập, 24 món, 12 tài liệu RAG)
dotnet run --project backend/SmartFitness.Api -- --seed-demo

# 4. Khởi động frontend PWA (dùng kèm Cloudflare Tunnel / ngrok để có HTTPS khi thử camera/PWA trên điện thoại)
Push-Location frontend; npm run dev; Pop-Location
```

*(Tùy chọn kiểm thử tải lớn trên PostgreSQL: chạy thêm `dotnet run --project backend/SmartFitness.Api -- --seed-perf`.)*
