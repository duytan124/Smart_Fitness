using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Rules;

namespace SmartFitness.Infra.Persistence;

public sealed record DemoSeedResult(
    int AdminCount,
    int StaffCount,
    int PtCount,
    int MemberCount,
    int EquipmentCount,
    int ExerciseCount,
    int FoodCount,
    int KnowledgeDocCount);

/// <summary>
/// Khởi tạo bộ dữ liệu kịch bản demo đầy đủ (idempotent, KHÔNG có PII thật — toàn bộ email *@seed.local):
/// - 14 thiết bị, 35 bài tập, 24 thực phẩm Việt Nam (CoreCatalogSeeder)
/// - 12 tài liệu RAG: 6 Public + 6 Internal (KnowledgeCatalogSeeder)
/// - 1 Admin, 2 Staff, 3 PT (Junior 5%, Senior 8%, Master 10%) kèm lịch rảnh T2–T7 07:00–21:00
/// - Gói HV (1/3/6/12 tháng), Gói PT (12/24 buổi), mã khuyến mãi WELCOME10 (10%)
/// - 30 hội viên mẫu bao phủ đủ trạng thái: Active, Expired, Frozen (3m+), Under-18, Chấn thương, Gói PT, Lịch PT đa trạng thái, Check-in, và nhóm ngừng hoạt động >= 8 ngày cho Churn Rule Dashboard.
/// </summary>
public static class DemoScenarioSeeder
{
    public const string AdminEmail = DevAdminSeeder.SeedAdminEmail;
    public const string AdminPassword = "Admin@123456";
    public const string StaffPassword = "Staff@123456";
    public const string PtPassword = "Pt@123456";
    public const string MemberPassword = "Member@123456";
    public const int ExpectedMemberCount = 30;

    private static readonly (string Email, string FullName, string EmployeeCode)[] StaffSeeds =
    [
        ("staff01@seed.local", "Nguyễn Minh Thư (Lễ tân 01)", "STF001"),
        ("staff02@seed.local", "Trần Quốc Bảo (Lễ tân 02)", "STF002")
    ];

    private static readonly (string Email, string FullName, PtTier Tier, decimal BaseSalary, decimal SessionRate, decimal CommissionPercent, string Bio)[] PtSeeds =
    [
        ("pt.junior@seed.local", "Lê Hoàng Nam (PT Junior)", PtTier.Junior, 6_000_000m, 180_000m, 5m,
            "Huấn luyện viên Junior chuyên xây dựng nền tảng sức mạnh và kỹ thuật cơ bản cho người mới."),
        ("pt.senior@seed.local", "Phạm Gia Huy (PT Senior)", PtTier.Senior, 8_000_000m, 250_000m, 8m,
            "Huấn luyện viên Senior chuyên phục hồi vận động, tăng cơ giảm mỡ và lập kế hoạch dinh dưỡng."),
        ("pt.master@seed.local", "Đặng Khánh Linh (PT Master)", PtTier.Master, 11_000_000m, 350_000m, 10m,
            "Huấn luyện viên Master với hơn 7 năm kinh nghiệm huấn luyện thể lực và điều chỉnh chấn thương.")
    ];

    private static readonly (string Name, string Description, int DurationDays, int DurationMonths, decimal PriceVnd)[] MembershipPlanSeeds =
    [
        ("Gói Hội viên 1 tháng", "Gói trải nghiệm đầy đủ khu tập và QR Check-in trong 30 ngày.", 30, 1, 500_000m),
        ("Gói Hội viên 3 tháng", "Gói tiêu chuẩn hỗ trợ bảo lưu tối đa 30 ngày.", 90, 3, 1_350_000m),
        ("Gói Hội viên 6 tháng", "Gói tiết kiệm dài hạn kèm lộ trình AI và theo dõi dinh dưỡng.", 180, 6, 2_500_000m),
        ("Gói Hội viên 12 tháng", "Gói năm ưu đãi tốt nhất cho hội viên gắn bó dài hạn.", 365, 12, 4_500_000m)
    ];

    private static readonly (string Name, string Description, int TotalSessions, int ValidityDays, decimal PriceVnd)[] PtPackageSeeds =
    [
        ("Gói PT 12 buổi", "Kèm cặp 1-1 cố định 120 phút/buổi cùng PT chuyên trách trong 60 ngày.", 12, 60, 4_800_000m),
        ("Gói PT 24 buổi", "Lộ trình chuyên sâu 24 buổi 1-1 kèm theo dõi thể trạng và chat trực tiếp.", 24, 120, 8_800_000m)
    ];

    private static readonly string[] VietnameseMemberNames =
    [
        "Nguyễn Bảo An", "Trần Gia Hân", "Lê Minh Khôi", "Phạm Thảo Vy", "Hoàng Đức Anh",
        "Vũ Ngọc Diệp", "Phan Tuấn Kiệt", "Đặng Phương Nhi", "Bùi Quang Huy", "Đỗ Hải Yến",
        "Hồ Thành Đạt", "Ngô Mai Chi", "Dương Phúc Thịnh", "Lý Kim Ngân", "Võ Trọng Nghĩa",
        "Trương Thanh Trúc", "Đinh Việt Hoàng", "Lâm Mỹ Duyên", "Cao Nhật Minh", "Mai Quỳnh Anh",
        "Đoàn Hữu Phước", "Tạ Lan Hương", "Chu Văn Long", "Kiều Bảo Trâm", "Lương Tiến Dũng",
        "Tăng Thu Hà", "Thái Gia Khánh", "Phùng Ngọc Ánh", "Châu Minh Quân", "Hà Khánh Vy"
    ];

    public static async Task<DemoSeedResult> SeedAsync(
        IServiceProvider serviceProvider,
        ILogger? logger = null,
        CancellationToken ct = default)
    {
        using var scope = serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SmartFitnessDbContext>();
        return await SeedAsync(dbContext, logger, ct);
    }

    public static async Task<DemoSeedResult> SeedAsync(
        SmartFitnessDbContext dbContext,
        ILogger? logger = null,
        CancellationToken ct = default)
    {
        await CoreCatalogSeeder.SeedAsync(dbContext, logger, ct);
        await KnowledgeCatalogSeeder.SeedAsync(dbContext, logger, ct);

        var nowUtc = VietnamTime.NowUtc;
        var todayVn = VietnamTime.Today;

        // Nạp trước người dùng theo email để bảo đảm idempotent 100%.
        var allEmails = new List<string> { AdminEmail };
        allEmails.AddRange(StaffSeeds.Select(s => s.Email));
        allEmails.AddRange(PtSeeds.Select(p => p.Email));
        for (var i = 1; i <= ExpectedMemberCount; i++)
        {
            allEmails.Add($"hv{i:D2}@seed.local");
        }

        var existingUsers = await dbContext.Users
            .Where(u => u.Email != null && allEmails.Contains(u.Email))
            .ToDictionaryAsync(u => u.Email!, StringComparer.OrdinalIgnoreCase, ct);

        // 1. Admin
        if (!existingUsers.TryGetValue(AdminEmail, out var adminUser))
        {
            adminUser = new User
            {
                Id = Guid.NewGuid(),
                Email = AdminEmail,
                Phone = null,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(AdminPassword, workFactor: 11),
                FullName = "Quản trị viên Smart Fitness",
                Role = UserRole.Admin,
                IsLocked = false,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };
            dbContext.Users.Add(adminUser);
            existingUsers[AdminEmail] = adminUser;
        }

        // 2. Staff (2)
        string? staffHash = null;
        var staffUsers = new List<User>(StaffSeeds.Length);
        var existingStaffProfileIds = await dbContext.StaffProfiles
            .Select(sp => sp.UserId)
            .ToHashSetAsync(ct);

        foreach (var seed in StaffSeeds)
        {
            if (!existingUsers.TryGetValue(seed.Email, out var staffUser))
            {
                staffHash ??= BCrypt.Net.BCrypt.HashPassword(StaffPassword, workFactor: 11);
                staffUser = new User
                {
                    Id = Guid.NewGuid(),
                    Email = seed.Email,
                    Phone = null,
                    PasswordHash = staffHash,
                    FullName = seed.FullName,
                    Role = UserRole.Staff,
                    IsLocked = false,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc
                };
                dbContext.Users.Add(staffUser);
                existingUsers[seed.Email] = staffUser;
            }

            if (!existingStaffProfileIds.Contains(staffUser.Id))
            {
                dbContext.StaffProfiles.Add(new StaffProfile
                {
                    UserId = staffUser.Id,
                    EmployeeCode = seed.EmployeeCode,
                    HiredAt = todayVn.AddMonths(-6),
                    IsActive = true,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc
                });
                existingStaffProfileIds.Add(staffUser.Id);
            }

            staffUsers.Add(staffUser);
        }

        // 3. PT (3) + weekly availability Mon–Sat 07:00–21:00
        string? ptHash = null;
        var ptUsers = new List<(User User, decimal SessionRate, decimal CommissionPercent)>(PtSeeds.Length);
        var existingPtProfileIds = await dbContext.PtProfiles
            .Select(pp => pp.UserId)
            .ToHashSetAsync(ct);

        foreach (var seed in PtSeeds)
        {
            if (!existingUsers.TryGetValue(seed.Email, out var ptUser))
            {
                ptHash ??= BCrypt.Net.BCrypt.HashPassword(PtPassword, workFactor: 11);
                ptUser = new User
                {
                    Id = Guid.NewGuid(),
                    Email = seed.Email,
                    Phone = null,
                    PasswordHash = ptHash,
                    FullName = seed.FullName,
                    Role = UserRole.PT,
                    IsLocked = false,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc
                };
                dbContext.Users.Add(ptUser);
                existingUsers[seed.Email] = ptUser;
            }

            if (!existingPtProfileIds.Contains(ptUser.Id))
            {
                dbContext.PtProfiles.Add(new PtProfile
                {
                    UserId = ptUser.Id,
                    Tier = seed.Tier,
                    BaseSalaryVnd = seed.BaseSalary,
                    SessionRateVnd = seed.SessionRate,
                    CommissionPercent = seed.CommissionPercent,
                    Bio = seed.Bio,
                    IsActive = true,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc
                });
                existingPtProfileIds.Add(ptUser.Id);
            }

            ptUsers.Add((ptUser, seed.SessionRate, seed.CommissionPercent));
        }

        await dbContext.SaveChangesAsync(ct);

        var ptIds = ptUsers.Select(p => p.User.Id).ToList();
        var existingAvailabilities = await dbContext.PtWeeklyAvailabilities
            .Where(a => ptIds.Contains(a.PtId))
            .Select(a => new { a.PtId, a.DayOfWeek })
            .ToListAsync(ct);
        var availabilitySet = existingAvailabilities
            .Select(a => (a.PtId, a.DayOfWeek))
            .ToHashSet();

        foreach (var pt in ptUsers)
        {
            // Thứ Hai (1) đến Thứ Bảy (6), 07:00–21:00
            for (var dow = 1; dow <= 6; dow++)
            {
                if (availabilitySet.Contains((pt.User.Id, dow)))
                {
                    continue;
                }

                dbContext.PtWeeklyAvailabilities.Add(new PtWeeklyAvailability
                {
                    Id = Guid.NewGuid(),
                    PtId = pt.User.Id,
                    DayOfWeek = dow,
                    StartTime = new TimeOnly(7, 0),
                    EndTime = new TimeOnly(21, 0),
                    IsActive = true,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc
                });
            }
        }

        // 4. Membership plans, PT packages, Promotion WELCOME10
        var existingPlans = await dbContext.MembershipPlans
            .ToDictionaryAsync(p => p.Name, StringComparer.OrdinalIgnoreCase, ct);
        foreach (var seed in MembershipPlanSeeds)
        {
            if (existingPlans.ContainsKey(seed.Name))
            {
                continue;
            }

            var plan = new MembershipPlan
            {
                Id = Guid.NewGuid(),
                Name = seed.Name,
                Description = seed.Description,
                DurationDays = seed.DurationDays,
                DurationMonths = seed.DurationMonths,
                PriceVnd = seed.PriceVnd,
                IsDiscontinued = false,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };
            dbContext.MembershipPlans.Add(plan);
            existingPlans[seed.Name] = plan;
        }

        var existingPackages = await dbContext.PtPackages
            .ToDictionaryAsync(p => p.Name, StringComparer.OrdinalIgnoreCase, ct);
        foreach (var seed in PtPackageSeeds)
        {
            if (existingPackages.ContainsKey(seed.Name))
            {
                continue;
            }

            var pkg = new PtPackage
            {
                Id = Guid.NewGuid(),
                Name = seed.Name,
                Description = seed.Description,
                TotalSessions = seed.TotalSessions,
                ValidityDays = seed.ValidityDays,
                PriceVnd = seed.PriceVnd,
                IsDiscontinued = false,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };
            dbContext.PtPackages.Add(pkg);
            existingPackages[seed.Name] = pkg;
        }

        var welcomePromo = await dbContext.Promotions
            .FirstOrDefaultAsync(p => p.Code == "WELCOME10", ct);
        if (welcomePromo is null)
        {
            welcomePromo = new Promotion
            {
                Id = Guid.NewGuid(),
                Code = "WELCOME10",
                Name = "Ưu đãi chào mừng hội viên mới 10%",
                DiscountType = DiscountType.Percent,
                DiscountValue = 10m,
                MaxUses = null,
                UsedCount = 0,
                ValidFrom = nowUtc.AddDays(-30),
                ValidTo = nowUtc.AddDays(365),
                IsActive = true,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };
            dbContext.Promotions.Add(welcomePromo);
        }
        else if (welcomePromo.MaxUses is not null)
        {
            welcomePromo.MaxUses = null;
            welcomePromo.UpdatedAt = nowUtc;
        }

        await dbContext.SaveChangesAsync(ct);

        var plan1m = existingPlans["Gói Hội viên 1 tháng"];
        var plan3m = existingPlans["Gói Hội viên 3 tháng"];
        var plan6m = existingPlans["Gói Hội viên 6 tháng"];
        var plan12m = existingPlans["Gói Hội viên 12 tháng"];
        var pkg12 = existingPackages["Gói PT 12 buổi"];
        var pkg24 = existingPackages["Gói PT 24 buổi"];

        // 5. 30 fake Members (hv01..hv30@seed.local)
        string? memberHash = null;
        var memberUsers = new User[ExpectedMemberCount];
        for (var i = 1; i <= ExpectedMemberCount; i++)
        {
            var email = $"hv{i:D2}@seed.local";
            if (!existingUsers.TryGetValue(email, out var user))
            {
                memberHash ??= BCrypt.Net.BCrypt.HashPassword(MemberPassword, workFactor: 11);
                user = new User
                {
                    Id = Guid.NewGuid(),
                    Email = email,
                    Phone = null,
                    PasswordHash = memberHash,
                    FullName = VietnameseMemberNames[i - 1],
                    Role = UserRole.Member,
                    IsLocked = false,
                    CreatedAt = nowUtc.AddDays(-Math.Max(30, 120 - i * 2)),
                    UpdatedAt = nowUtc
                };
                dbContext.Users.Add(user);
                existingUsers[email] = user;
            }

            memberUsers[i - 1] = user;
        }

        await dbContext.SaveChangesAsync(ct);

        var memberIds = memberUsers.Select(u => u.Id).ToList();
        var existingWelcomeVoucherMemberIds = await dbContext.MemberVouchers
            .Where(v => v.PromotionId == welcomePromo.Id && memberIds.Contains(v.MemberId))
            .Select(v => v.MemberId)
            .ToHashSetAsync(ct);
        foreach (var memberId in memberIds)
        {
            if (!existingWelcomeVoucherMemberIds.Contains(memberId))
            {
                dbContext.MemberVouchers.Add(new MemberVoucher
                {
                    Id = Guid.NewGuid(),
                    PromotionId = welcomePromo.Id,
                    MemberId = memberId,
                    ReceivedAt = nowUtc,
                    IsUsed = false
                });
            }
        }
        var existingProfileIds = await dbContext.MemberProfiles
            .Where(p => memberIds.Contains(p.UserId))
            .Select(p => p.UserId)
            .ToHashSetAsync(ct);
        var existingMeasurementMemberIds = await dbContext.BodyMeasurements
            .Where(b => memberIds.Contains(b.MemberId))
            .Select(b => b.MemberId)
            .ToHashSetAsync(ct);
        var existingInjuries = (await dbContext.MemberInjuries
            .Where(inj => memberIds.Contains(inj.MemberId))
            .Select(inj => new { inj.MemberId, inj.InjuryCode })
            .ToListAsync(ct))
            .Select(x => (x.MemberId, x.InjuryCode))
            .ToHashSet();
        var existingTxnRefs = await dbContext.Invoices
            .Where(inv => inv.VnpTxnRef.StartsWith("SEED-"))
            .Select(inv => inv.VnpTxnRef)
            .ToHashSetAsync(ct);
        var existingMemberCheckins = await dbContext.CheckinLogs
            .Where(c => memberIds.Contains(c.MemberId))
            .Select(c => c.MemberId)
            .ToHashSetAsync(ct);
        var existingMemberBookings = await dbContext.PtBookings
            .Where(b => memberIds.Contains(b.MemberId))
            .Select(b => b.MemberId)
            .ToHashSetAsync(ct);

        var staffPrimaryId = staffUsers[0].Id;

        for (var idx = 0; idx < ExpectedMemberCount; idx++)
        {
            var number = idx + 1;
            var member = memberUsers[idx];

            // Phân nhóm trạng thái phong phú cho 30 hội viên mẫu:
            // hv01-hv02: Dưới 18 tuổi (Active 3m, không tính REE/TDEE theo BR-06)
            // hv03-hv06: Active + gói PT + chấn thương active (KNEE_INJURY / LOWER_BACK / SHOULDER_IMPINGEMENT)
            // hv07-hv10: Active + gói PT (đủ 3 PT tiers)
            // hv11-hv12: Active 1m check-in đều
            // hv13-hv16: Expired
            // hv17-hv18: Frozen (gói 3m/6m + FreezeRecord)
            // hv19-hv24: Active check-in đều
            // hv25-hv30: Active nhưng ngừng check-in >= 9 ngày (kích hoạt cảnh báo Churn Rule-based!)
            var isUnder18 = number is 1 or 2;
            var dob = isUnder18
                ? todayVn.AddYears(number == 1 ? -16 : -17)
                : todayVn.AddYears(-(20 + (number % 25))).AddDays(-number * 7);
            var gender = number % 2 == 0 ? Gender.Female : Gender.Male;
            var heightCm = gender == Gender.Male ? 168m + (number % 14) : 155m + (number % 12);
            var weightKg = gender == Gender.Male ? 62m + (number % 22) : 48m + (number % 16);
            var activity = (number % 3) switch
            {
                0 => ActivityLevel.Active,
                1 => ActivityLevel.Moderate,
                _ => ActivityLevel.Sedentary
            };
            var goal = (number % 3) switch
            {
                0 => FitnessGoal.GainMuscle,
                1 => FitnessGoal.LoseFat,
                _ => FitnessGoal.Maintain
            };

            var injuriesToAdd = number switch
            {
                3 => new[] { (InjuryCatalog.KneeInjury, InjurySeverity.Moderate, "Đau nhẹ khớp gối phải khi Squat sâu") },
                4 => new[] { (InjuryCatalog.LowerBack, InjurySeverity.Moderate, "Đau vùng thắt lưng dưới sau ngồi lâu") },
                5 => new[] { (InjuryCatalog.ShoulderImpingement, InjurySeverity.Mild, "Khó chịu vai trái khi đẩy qua đầu") },
                6 => new[]
                {
                    (InjuryCatalog.KneeInjury, InjurySeverity.Severe, "Hồi phục dây chằng chéo trước"),
                    (InjuryCatalog.LowerBack, InjurySeverity.Mild, "Căng cơ thắt lưng")
                },
                _ => []
            };

            if (!existingProfileIds.Contains(member.Id))
            {
                dbContext.MemberProfiles.Add(new MemberProfile
                {
                    UserId = member.Id,
                    DateOfBirth = dob,
                    Gender = gender,
                    HeightCm = heightCm,
                    WeightKg = weightKg,
                    ActivityLevel = activity,
                    Goal = goal,
                    HasActiveInjuryAlert = injuriesToAdd.Length > 0,
                    UpdatedAt = nowUtc
                });
            }

            if (!existingMeasurementMemberIds.Contains(member.Id))
            {
                var metrics = BodyMetricsCalculator.Calculate(dob, gender, heightCm, weightKg, activity, todayVn);
                dbContext.BodyMeasurements.Add(new BodyMeasurement
                {
                    Id = Guid.NewGuid(),
                    MemberId = member.Id,
                    HeightCm = heightCm,
                    WeightKg = weightKg,
                    Bmi = metrics.Bmi,
                    ReeKcal = metrics.ReeKcal,
                    TdeeKcal = metrics.TdeeKcal,
                    IsUnder18 = metrics.IsUnder18,
                    FormulaVersion = metrics.FormulaVersion,
                    MeasuredAt = nowUtc.AddDays(-7)
                });
            }

            foreach (var (code, severity, note) in injuriesToAdd)
            {
                if (existingInjuries.Contains((member.Id, code)))
                {
                    continue;
                }

                dbContext.MemberInjuries.Add(new MemberInjury
                {
                    Id = Guid.NewGuid(),
                    MemberId = member.Id,
                    InjuryCode = code,
                    Severity = severity,
                    Note = note,
                    IsActive = true,
                    CreatedAt = nowUtc.AddDays(-14),
                    UpdatedAt = nowUtc.AddDays(-14)
                });
            }

            // Hóa đơn & Gói hội viên HV
            var hvTxnRef = $"SEED-HV-{number:D2}";
            var isExpired = number is >= 13 and <= 16;
            var isFrozen = number is 17 or 18;
            var selectedPlan = number switch
            {
                11 or 12 => plan1m,
                1 or 2 or 6 or 7 or 17 or 25 or 26 => plan3m,
                3 or 4 or 8 or 9 or 18 or >= 27 => plan6m,
                5 or 10 or 19 or 20 => plan12m,
                _ => plan3m
            };

            Subscription? hvSub = null;
            if (!existingTxnRefs.Contains(hvTxnRef))
            {
                var paidAt = isExpired
                    ? nowUtc.AddDays(-selectedPlan.DurationDays - 15)
                    : nowUtc.AddDays(-(10 + (number % 18)));
                var startAt = paidAt;
                var endAt = isExpired
                    ? nowUtc.AddDays(-10 - (number % 5))
                    : startAt.AddDays(selectedPlan.DurationDays);
                var status = isExpired
                    ? SubscriptionRecordStatus.Expired
                    : isFrozen
                        ? SubscriptionRecordStatus.Frozen
                        : SubscriptionRecordStatus.Active;

                var invoice = new Invoice
                {
                    Id = Guid.NewGuid(),
                    MemberId = member.Id,
                    PlanKind = SubscriptionKind.Hv,
                    MembershipPlanId = selectedPlan.Id,
                    OriginalAmountVnd = selectedPlan.PriceVnd,
                    DiscountAmountVnd = 0m,
                    FinalAmountVnd = selectedPlan.PriceVnd,
                    PaymentMethod = number % 2 == 0 ? PaymentMethod.Cash : PaymentMethod.VnPay,
                    Status = InvoiceStatus.Paid,
                    VnpTxnRef = hvTxnRef,
                    VnpResponseCode = number % 2 == 0 ? null : "00",
                    StaffId = number % 2 == 0 ? staffPrimaryId : null,
                    PaidAt = paidAt,
                    ExpiresAt = paidAt.AddMinutes(30),
                    CreatedAt = paidAt,
                    UpdatedAt = paidAt
                };
                dbContext.Invoices.Add(invoice);

                hvSub = new Subscription
                {
                    Id = Guid.NewGuid(),
                    MemberId = member.Id,
                    Kind = SubscriptionKind.Hv,
                    MembershipPlanId = selectedPlan.Id,
                    InvoiceId = invoice.Id,
                    Status = status,
                    StartAt = startAt,
                    EndAt = endAt,
                    FreezeUsed = isFrozen,
                    FrozenAt = isFrozen ? nowUtc.AddDays(-5) : null,
                    DurationMonthsSnapshot = selectedPlan.DurationMonths,
                    CreatedAt = paidAt,
                    UpdatedAt = nowUtc
                };
                dbContext.Subscriptions.Add(hvSub);

                if (isFrozen)
                {
                    dbContext.FreezeRecords.Add(new FreezeRecord
                    {
                        Id = Guid.NewGuid(),
                        SubscriptionId = hvSub.Id,
                        RequestedByUserId = member.Id,
                        StartDate = todayVn.AddDays(-5),
                        EndDate = todayVn.AddDays(9),
                        ActualDays = 14,
                        Reason = "Đi công tác ngắn ngày (dữ liệu demo)",
                        Status = FreezeStatus.Active,
                        CreatedAt = nowUtc.AddDays(-5),
                        UpdatedAt = nowUtc.AddDays(-5)
                    });
                }

                existingTxnRefs.Add(hvTxnRef);
            }

            // Gói PT cho hv03..hv10
            if (number is >= 3 and <= 10)
            {
                var ptTxnRef = $"SEED-PT-{number:D2}";
                if (!existingTxnRefs.Contains(ptTxnRef))
                {
                    var ptInfo = ptUsers[(number - 3) % ptUsers.Count];
                    var pkg = number is 5 or 9 ? pkg24 : pkg12;
                    var paidAt = nowUtc.AddDays(-12 - (number % 7));
                    var ptInvoice = new Invoice
                    {
                        Id = Guid.NewGuid(),
                        MemberId = member.Id,
                        PlanKind = SubscriptionKind.Pt,
                        PtPackageId = pkg.Id,
                        AssignedPtId = ptInfo.User.Id,
                        SellerPtId = ptInfo.User.Id,
                        OriginalAmountVnd = pkg.PriceVnd,
                        DiscountAmountVnd = 0m,
                        FinalAmountVnd = pkg.PriceVnd,
                        PaymentMethod = PaymentMethod.VnPay,
                        Status = InvoiceStatus.Paid,
                        VnpTxnRef = ptTxnRef,
                        VnpResponseCode = "00",
                        PaidAt = paidAt,
                        ExpiresAt = paidAt.AddMinutes(30),
                        CreatedAt = paidAt,
                        UpdatedAt = paidAt
                    };
                    dbContext.Invoices.Add(ptInvoice);

                    var ptSub = new Subscription
                    {
                        Id = Guid.NewGuid(),
                        MemberId = member.Id,
                        Kind = SubscriptionKind.Pt,
                        PtPackageId = pkg.Id,
                        InvoiceId = ptInvoice.Id,
                        Status = SubscriptionRecordStatus.Active,
                        StartAt = paidAt,
                        EndAt = paidAt.AddDays(pkg.ValidityDays),
                        TotalSessions = pkg.TotalSessions,
                        UsedSessions = 0,
                        HeldSessions = 0,
                        AssignedPtId = ptInfo.User.Id,
                        SellerPtId = ptInfo.User.Id,
                        CommissionRateSnapshot = ptInfo.CommissionPercent,
                        DurationMonthsSnapshot = 0,
                        CreatedAt = paidAt,
                        UpdatedAt = paidAt
                    };
                    dbContext.Subscriptions.Add(ptSub);

                    // Tạo các lịch PT mẫu đa trạng thái (chỉ nếu hội viên chưa có lịch).
                    if (!existingMemberBookings.Contains(member.Id))
                    {
                        SeedSampleBookingsForMember(
                            dbContext,
                            number,
                            member.Id,
                            ptInfo.User.Id,
                            ptInfo.SessionRate,
                            ptSub,
                            nowUtc,
                            todayVn);
                        existingMemberBookings.Add(member.Id);
                    }

                    existingTxnRefs.Add(ptTxnRef);
                }
            }

            // Nhật ký Check-in
            if (!existingMemberCheckins.Contains(member.Id))
            {
                if (isExpired)
                {
                    AddCheckin(dbContext, member.Id, staffPrimaryId, todayVn.AddDays(-25), 18);
                }
                else if (isFrozen)
                {
                    AddCheckin(dbContext, member.Id, staffPrimaryId, todayVn.AddDays(-9), 19);
                }
                else if (number >= 25)
                {
                    // Nhóm nguy cơ bỏ tập (Churn Rule-based): Active nhưng ngừng check-in 9..19 ngày!
                    var daysInactive = 9 + (number - 25) * 2;
                    AddCheckin(dbContext, member.Id, staffPrimaryId, todayVn.AddDays(-daysInactive), 18);
                }
                else
                {
                    // Nhóm tập đều gần đây
                    AddCheckin(dbContext, member.Id, staffPrimaryId, todayVn.AddDays(-1), 7 + (number % 12));
                    AddCheckin(dbContext, member.Id, staffPrimaryId, todayVn.AddDays(-3), 17 + (number % 3));
                }
            }
        }

        await dbContext.SaveChangesAsync(ct);

        var result = new DemoSeedResult(
            AdminCount: await dbContext.Users.CountAsync(u => u.Email == AdminEmail, ct),
            StaffCount: await dbContext.Users.CountAsync(u => u.Email != null && u.Email.StartsWith("staff") && u.Email.EndsWith("@seed.local"), ct),
            PtCount: await dbContext.Users.CountAsync(u => u.Email != null && u.Email.StartsWith("pt.") && u.Email.EndsWith("@seed.local"), ct),
            MemberCount: await dbContext.Users.CountAsync(u => u.Email != null && u.Email.StartsWith("hv") && u.Email.EndsWith("@seed.local"), ct),
            EquipmentCount: await dbContext.GymEquipments.CountAsync(ct),
            ExerciseCount: await dbContext.Exercises.CountAsync(ct),
            FoodCount: await dbContext.FoodItems.CountAsync(ct),
            KnowledgeDocCount: await dbContext.KnowledgeDocs.CountAsync(ct));

        logger?.LogInformation(
            "Đã đồng bộ dữ liệu demo: Admin={Admin}, Staff={Staff}, PT={Pt}, Member={Member}, Equipment={Eq}, Exercise={Ex}, Food={Food}, Knowledge={Kb}.",
            result.AdminCount,
            result.StaffCount,
            result.PtCount,
            result.MemberCount,
            result.EquipmentCount,
            result.ExerciseCount,
            result.FoodCount,
            result.KnowledgeDocCount);

        return result;
    }

    private static void SeedSampleBookingsForMember(
        SmartFitnessDbContext dbContext,
        int memberNumber,
        Guid memberId,
        Guid ptId,
        decimal sessionRate,
        Subscription ptSub,
        DateTimeOffset nowUtc,
        DateOnly todayVn)
    {
        DateTimeOffset SlotStart(int dayOffset, int hour)
        {
            var date = todayVn.AddDays(dayOffset);
            var local = new DateTimeOffset(date.Year, date.Month, date.Day, hour, 0, 0, TimeSpan.FromHours(7));
            return local.ToUniversalTime();
        }

        void AddBooking(int dayOffset, int hour, PtBookingStatus status, bool holdActive, string? reason = null)
        {
            var startAt = SlotStart(dayOffset, hour);
            var endAt = startAt.AddMinutes(120);
            dbContext.PtBookings.Add(new PtBooking
            {
                Id = Guid.NewGuid(),
                MemberId = memberId,
                PtId = ptId,
                SubscriptionId = ptSub.Id,
                StartAt = startAt,
                EndAt = endAt,
                Status = status,
                SessionRateSnapshotVnd = sessionRate,
                HoldSessionActive = holdActive,
                CancelReason = status is PtBookingStatus.Cancelled or PtBookingStatus.LateCancelled ? reason : null,
                PtCompletedAt = status is PtBookingStatus.Completed or PtBookingStatus.PtCompletedPendingMember ? endAt : null,
                MemberConfirmDeadlineAt = status == PtBookingStatus.PtCompletedPendingMember ? nowUtc.AddHours(20) : null,
                DisputeReason = status == PtBookingStatus.DisputedPendingResolution ? reason : null,
                DisputeDeadlineAt = status == PtBookingStatus.DisputedPendingResolution ? nowUtc.AddHours(48) : null,
                CreatedAt = startAt.AddDays(-1),
                UpdatedAt = nowUtc
            });

            if (holdActive)
            {
                ptSub.HeldSessions++;
            }
            if (status is PtBookingStatus.Completed or PtBookingStatus.LateCancelled or PtBookingStatus.MemberNoShow)
            {
                ptSub.UsedSessions++;
            }
        }

        switch (memberNumber)
        {
            case 3:
                AddBooking(-3, 9, PtBookingStatus.Completed, holdActive: false);
                AddBooking(-1, 15, PtBookingStatus.PtCompletedPendingMember, holdActive: true);
                AddBooking(2, 9, PtBookingStatus.Approved, holdActive: true);
                break;
            case 4:
                AddBooking(-2, 11, PtBookingStatus.Cancelled, holdActive: false, "Hội viên bận việc cá nhân trước mốc 3 giờ");
                AddBooking(3, 14, PtBookingStatus.Pending, holdActive: true);
                break;
            case 5:
                AddBooking(-5, 16, PtBookingStatus.MemberNoShow, holdActive: false);
                AddBooking(-4, 18, PtBookingStatus.LateCancelled, holdActive: false, "Báo hủy dưới 3 giờ");
                AddBooking(-1, 10, PtBookingStatus.DisputedPendingResolution, holdActive: true, "Hội viên phản hồi đã đến phòng tập đúng giờ");
                break;
            case 6:
                AddBooking(4, 9, PtBookingStatus.Approved, holdActive: true);
                break;
            case 7:
                AddBooking(-6, 14, PtBookingStatus.Completed, holdActive: false);
                break;
            case 8:
                AddBooking(5, 17, PtBookingStatus.Pending, holdActive: true);
                break;
            default:
                AddBooking(6, 10, PtBookingStatus.Approved, holdActive: true);
                break;
        }
    }

    private static void AddCheckin(
        SmartFitnessDbContext dbContext,
        Guid memberId,
        Guid staffId,
        DateOnly vietnamDate,
        int hourVn)
    {
        var safeHour = Math.Clamp(hourVn, 5, 21);
        var checkedInAt = new DateTimeOffset(
            vietnamDate.Year,
            vietnamDate.Month,
            vietnamDate.Day,
            safeHour,
            15,
            0,
            TimeSpan.FromHours(7)).ToUniversalTime();

        dbContext.CheckinLogs.Add(new CheckinLog
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            Method = CheckinMethod.Qr,
            StaffId = staffId,
            Status = CheckinStatus.Success,
            IsFirstCheckinToday = true,
            VietnamDate = vietnamDate,
            CheckedInAt = checkedInAt
        });
    }
}
