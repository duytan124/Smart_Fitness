## Tóm tắt thay đổi

- 

## Quy tắc tiêu đề & gộp nhánh

- **PR tính năng / sửa lỗi** (vào `develop` hoặc hotfix vào `main`): tiêu đề bắt buộc theo chuẩn **Conventional Commits** (`feat:`, `fix:`, `refactor:`, `style:`, `docs:`, `test:`, `chore:`, `ci:`, `perf:`, `build:`, `revert:`).
- **PR gộp nhánh `develop -> main`** (cùng kho lưu trữ): tự động được miễn kiểm tra tiêu đề tại workflow `PR Title Check` vì GitHub mặc định điền `"Develop"`; vui lòng chọn **Create a merge commit** (không dùng Squash) để bảo toàn lịch sử commit trên `develop`.

## Checklist kiểm tra trước khi gộp

- [ ] **Backend** (nếu có thay đổi): đã chạy **đầy đủ toàn bộ suite** `dotnet test backend/SmartFitness.Tests/SmartFitness.Tests.csproj -c Release` (không chỉ lọc `--filter` một class).
- [ ] **Frontend** (nếu có thay đổi): đã chạy `cd frontend && npm run build` (`vue-tsc -b && vite build`) thành công.
- [ ] **AI Service** (nếu có thay đổi): đã chạy `cd ai-service && python -m pytest -v` thành công.
- [ ] Không chứa bí mật / `.env` / dữ liệu nhạy cảm trong commit.
