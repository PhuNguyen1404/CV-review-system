# Plan — Nộp và duyệt hồ sơ học bổng

_Drafted: 2027-01-01 · Status: executing_

## Summary
Xây từ đầu một Web API ASP.NET Core (.NET 10) + EF Core + PostgreSQL để sinh viên nộp hồ sơ xin học bổng kèm tài
liệu, giảng viên duyệt bước 1 và trưởng khoa duyệt bước 2. Quy tắc nghiệp vụ nằm trong entity `Application`, mọi
chuyển trạng thái ghi audit, chống xung đột bằng `rowVersion` (xmin), email gửi qua outbox bằng worker nền tới
Mailpit. Kèm theo một knowledge base ngắn trong repo (CLAUDE.md định tuyến, ARCHITECTURE, product spec, ADR, script
khởi động) để các phiên sau làm tiếp không phải đoán.

## Environment
- Mode: single-repo
- Host root: C:/Coding/CV review system
- Plans root: plans/
- Code paths in specs are relative to: repo root
- Write guard: none
- After merge (host steps): none
- UI surface: none
- Review standards: auto
- Language: Tiếng Việt cho mọi thứ người đọc (hội thoại, báo cáo, văn xuôi trong file). Heading template, enum, lệnh, mã lỗi, identifier giữ tiếng Anh.

## Affected repos / modules
| Repo or module | Role in this feature | Kind of change |
| --- | --- | --- |
| `src/CvReview.Domain` | Entity và quy tắc chuyển trạng thái | new |
| `src/CvReview.Api` | API, EF Core, auth, file, outbox | new |
| `tests/CvReview.Domain.Tests`, `tests/CvReview.Api.Tests` | Test unit và tích hợp | new |
| `CLAUDE.md`, `ARCHITECTURE.md`, `docs/`, `scripts/` | Knowledge base và harness cho agent | new |

## Execution
- Mode: by-group
- UI check: none
- Git: commit
- Branch: feature/scholarship-review
- UI tooling: not needed
- `Status:` at the top goes `draft` → `awaiting-approval` → `executing` → `done` | `blocked`.

## References
- System context: `./SYSTEM-CONTEXT.md`
- Testcases (agreed BEFORE implementation): `./testcases.md`
- Task specs: `./tasks/`
- Execution trail (created when execution starts): `./PROGRESS.md`
- Findings and what became of them (created by the first triage): `./ISSUES.md`
- Readable view of all of the above, generated — do not edit: `./dashboard.html`

## Global acceptance criteria
- [ ] Bảy quy tắc nghiệp vụ và bảng chuyển trạng thái được thực thi trong `Application`; mọi chuyển đổi ngoài bảng báo lỗi (TC-34).
- [ ] Người nộp A không xem, sửa, tải được gì của người nộp B (TC-53, TC-63, TC-81).
- [ ] Hai người cùng nhận một hồ sơ: chỉ một người thành công (TC-75).
- [ ] Gửi email lỗi không ảnh hưởng kết quả duyệt và được gửi lại sau (TC-93).
- [ ] `dotnet build`, `dotnet format --verify-no-changes`, `dotnet test` đều xanh trên PostgreSQL thật.
- [ ] Một phiên mới chỉ cần đọc `CLAUDE.md` và chạy `scripts/init.ps1` là biết cách chạy, kiểm tra và làm tiếp.

## Testcase gate
- [x] User has reviewed and agreed to `testcases.md`. **Execution must not start before this
      box is ticked.**

## Tasks

| id | title | repo | group | depends_on | model | risk | ui_verify | status |
|----|-------|------|-------|-----------|-------|------|-----------|--------|
| task-001 | Tạo solution, project, cấu hình build và lỗi domain | — | 1 | — | haiku | low | none | done |
| task-012 | Viết knowledge base và harness cho agent | — | 1 | — | haiku | low | none | done |
| task-002 | Viết model domain và quy tắc nháp/nộp | — | 1 | task-001 | sonnet | low | none | done |
| task-013 | Viết lưu file cục bộ và danh sách loại file cho phép | — | 1 | task-001 | haiku | high | none | done |
| task-003 | Dựng nền API: JWT, ProblemDetails, rate limit, OpenAPI | — | 1 | task-001 | sonnet | high | none | done |
| task-004 | Thêm EF Core, migration đầu, seed, đăng nhập và fixture test | — | 1 | task-002, task-003, task-013 | sonnet | high | none | needs-human |
| task-005 | Thêm tạo, sửa, xem hồ sơ và danh sách hồ sơ của tôi | — | 1 | task-004 | haiku | high | none | needs-human |
| task-006 | Thêm tải lên, tải xuống, xóa tài liệu và nộp hồ sơ | — | 1 | task-004 | sonnet | high | none | needs-human |
| task-007 | Thêm chuyển trạng thái duyệt vào domain và bảng reviews | — | 2 | task-006 | sonnet | high | none | needs-human |
| task-008 | Thêm endpoint nhận, duyệt, từ chối, yêu cầu bổ sung, nộp lại | — | 2 | task-007 | sonnet | high | none | needs-human |
| task-009 | Thêm hàng chờ duyệt và lịch sử hồ sơ | — | 2 | task-007 | haiku | high | none | needs-human |
| task-010 | Gửi email qua outbox với worker nền và gửi lại khi lỗi | — | 3 | task-008 | sonnet | high | none | todo |
| task-011 | Hoàn thiện README, file .http và ghi nợ kỹ thuật | — | 3 | task-008, task-009 | haiku | low | none | todo |

`status`: `todo` → `in-progress` → `implemented` (written, its group not checked yet) → `done`;
or `blocked` | `needs-human`. `ui_verify`: `none` until the user switches the UI check on, then
`browser` | `mobile`.

## Groups — each one is a shippable slice

### Group 1 — Người nộp: đăng nhập, tạo nháp, tài liệu, nộp hồ sơ
- [x] Reachable: `POST /api/auth/login`, `POST/GET/PUT /api/applications`, `GET /api/me/applications`, `…/documents`, `…/submit` — mở được từ Swagger UI
- [x] Demonstrable: sinh viên đăng nhập, tạo nháp, tải PDF, nộp; hồ sơ sang Submitted bước 1 (TC-50 → TC-66); người khác nhận 404 (TC-53, TC-63)

### Group 2 — Người duyệt: hàng chờ, nhận, duyệt hai bước, từ chối, bổ sung
- [ ] Reachable: `POST /api/applications/{id}/claim|approve|reject|request-info|resubmit`, `GET /api/me/review-queue`, `GET /api/applications/{id}/history`
- [ ] Demonstrable: hồ sơ đi hết hai bước tới Approved (TC-70), bổ sung quay về đúng bước (TC-72), hai người cùng nhận chỉ một thắng (TC-75)

### Group 3 — Email qua outbox và tài liệu vận hành
- [ ] Reachable: `OutboxWorker` là hosted service chạy cùng app; `TransitionRecorder` ghi outbox khi duyệt xong / từ chối / yêu cầu bổ sung
- [ ] Demonstrable: duyệt xong thấy email trong Mailpit; sender lỗi thì hồ sơ vẫn Approved và email được gửi lại (TC-93)

## Gate

```gate
build  | group | . | dotnet build CvReview.slnx --nologo -m:{workers}
format | group | . | dotnet format CvReview.slnx --verify-no-changes
test   | group | . | dotnet test CvReview.slnx --nologo
```

## Manual verification queue

| task | criterion left unverified | why | steps to check by hand |
|---|---|---|---|

## After execution / merge
- [ ] Write guard re-locked (e.g. grant file deleted), if any
- [ ] Host after-merge steps from Environment run
- [ ] Manual verification queue is empty, or the user has confirmed every open row

## Notes / open questions
- **Cần PostgreSQL trước khi chạy gate.** Máy chưa có PostgreSQL hay Docker. Cài PostgreSQL 16+ (localhost:5432) và đặt biến môi trường người dùng `CVR_TEST_PG=Host=localhost;Port=5432;Username=postgres;Password=<mật khẩu>` trước khi bắt đầu; nếu không, bước `test` của mọi nhóm sẽ đỏ.
- Mailpit chỉ cần để xem email bằng mắt khi chạy app (nhóm 3); test dùng sender giả.
- Bản đầu không có "trả lại hồ sơ đã nhận": người duyệt đã nhận mà không xử lý thì hồ sơ đứng đó (ghi trong tech-debt).
- Người duyệt (Lecturer/Dean) được xem mọi hồ sơ không còn là nháp; sinh viên chỉ xem hồ sơ của mình.
