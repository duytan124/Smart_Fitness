using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Rules;

namespace SmartFitness.Infra.Persistence;

/// <summary>
/// Khởi tạo dữ liệu danh mục lõi chuẩn (idempotent theo mã Code):
/// 14 thiết bị (đủ 4 trạng thái BR-02), 35 bài tập có hướng dẫn tiếng Việt &amp; tag chấn thương, 24 thực phẩm Việt Nam.
/// </summary>
public static class CoreCatalogSeeder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private sealed record EquipmentSeedItem(
        string Code,
        string Name,
        string Zone,
        string Description,
        GymEquipmentStatus Status);

    private sealed record ExerciseSeedItem(
        string Code,
        string Name,
        string? EquipmentCode,
        MuscleGroup PrimaryMuscle,
        MuscleGroup[] SecondaryMuscles,
        ExerciseDifficulty Difficulty,
        string SetupGuide,
        string[] Contraindications);

    private sealed record FoodSeedItem(
        string Code,
        string Name,
        string ServingUnit,
        decimal Calories,
        decimal ProteinG,
        decimal CarbG,
        decimal FatG,
        string[] MealTags,
        bool IsSnackAllowed);

    private static readonly EquipmentSeedItem[] EquipmentSeeds =
    [
        new("EQ-RACK-01", "Khung gánh tạ Power Squat Rack", "Khu Tạ nặng", "Khung gánh tạ đa năng có chốt an toàn hai bên, thanh đòn Olympic 20kg.", GymEquipmentStatus.Available),
        new("EQ-BENCH-01", "Ghế đẩy ngực Olympic Bench Press", "Khu Ngực", "Ghế phẳng tiêu chuẩn có giá đỡ thanh đòn 2 nấc chiều cao.", GymEquipmentStatus.Available),
        new("EQ-CABLE-01", "Dàn kéo cáp đa năng Dual Cable Crossover", "Khu Cáp đa năng", "Hai cột ròng rọc điều chỉnh độ cao linh hoạt kèm dây thừng và tay cầm đơn.", GymEquipmentStatus.Available),
        new("EQ-LEGPRESS-01", "Máy đạp chân nghiêng 45 độ Leg Press", "Khu Chân", "Bàn đạp rộng chống trượt, có khóa an toàn hai bên hông.", GymEquipmentStatus.Available),
        new("EQ-LATPULL-01", "Máy kéo xô Lat Pulldown", "Khu Lưng", "Có đệm giữ đùi điều chỉnh được, phù hợp thanh kéo dài và tay cầm chữ V.", GymEquipmentStatus.Available),
        new("EQ-DB-01", "Kệ tạ đơn Dumbbell Rack (2–40 kg)", "Khu Tạ tự do", "Bộ tạ đơn bọc cao su đầy đủ mức tạ từ 2kg đến 40kg kèm ghế điều chỉnh.", GymEquipmentStatus.Available),
        new("EQ-TREAD-01", "Máy chạy bộ Skillrun Treadmill", "Khu Cardio", "Điều chỉnh tốc độ tối đa 20km/h và độ dốc đến 15%, có kẹp an toàn.", GymEquipmentStatus.Available),
        new("EQ-SMITH-01", "Máy đẩy tạ trợ lực Smith Machine", "Khu Tạ nặng", "Ray trượt thẳng đứng có chốt khóa xoay cổ tay an toàn.", GymEquipmentStatus.Available),
        new("EQ-ROW-01", "Máy kéo lưng ngồi Seated Cable Row", "Khu Lưng", "Có bàn đạp chân chắc chắn và tay cầm đôi kéo cáp ngang.", GymEquipmentStatus.Available),
        new("EQ-CHEST-01", "Máy ép ngực Pec Deck / Chest Fly", "Khu Ngực", "Ghế chỉnh độ cao theo chiều dài tay, biên độ vai an toàn.", GymEquipmentStatus.Available),
        new("EQ-BIKE-01", "Xe đạp tập trong nhà Spinning Bike", "Khu Cardio", "Chỉnh kháng lực bằng núm xoay từ tính, đồng hồ đo nhịp đạp.", GymEquipmentStatus.Available),
        new("EQ-SHPRESS-01", "Máy đẩy vai ngồi Shoulder Press Machine", "Khu Vai", "Đang kiểm tra cáp và bôi trơn ray trượt định kỳ.", GymEquipmentStatus.Maintenance),
        new("EQ-LEGCURL-01", "Máy móc đùi sau Lying Leg Curl", "Khu Chân", "Đệm cổ chân bị rách và kẹt chốt chỉnh góc, chờ thay linh kiện.", GymEquipmentStatus.Broken),
        new("EQ-OLDMILL-01", "Máy chạy bộ cơ đời cũ", "Kho thiết bị", "Thiết bị đã ngừng khai thác và thanh lý khỏi khu tập chính.", GymEquipmentStatus.Decommissioned)
    ];

    private static readonly ExerciseSeedItem[] ExerciseSeeds =
    [
        // Chân (6)
        new("EX-BB-SQUAT", "Squat thanh đòn (Back Squat)", "EQ-RACK-01", MuscleGroup.Legs, [MuscleGroup.Core, MuscleGroup.FullBody], ExerciseDifficulty.Intermediate,
            "Chỉnh giá đỡ ngang giữa ngực, đặt thanh đòn lên cầu vai trên. Đứng rộng hơn vai, mũi chân chếch 20–30 độ. Hít sâu gồng core, hạ hông kiểm soát giữ lưng trung tính, đầu gối hướng theo mũi chân, rồi đạp mạnh gót đứng lên.",
            [InjuryCatalog.KneeInjury, InjuryCatalog.LowerBack, InjuryCatalog.HipPain, InjuryCatalog.NeckCervical]),
        new("EX-FRONT-SQUAT", "Squat phía trước (Front Squat)", "EQ-RACK-01", MuscleGroup.Legs, [MuscleGroup.Core], ExerciseDifficulty.Advanced,
            "Đặt thanh đòn lên mặt trước vai, nâng cao khuỷu tay song song sàn. Giữ ngực mở, lưng thẳng đứng, hạ sâu trong biên độ an toàn rồi đẩy gót trở về vị trí đầu.",
            [InjuryCatalog.KneeInjury, InjuryCatalog.WristStrain, InjuryCatalog.LowerBack]),
        new("EX-LEG-PRESS", "Đạp chân nghiêng 45 độ (Leg Press)", "EQ-LEGPRESS-01", MuscleGroup.Legs, [MuscleGroup.Core], ExerciseDifficulty.Beginner,
            "Ngồi sát lưng và mông vào đệm ghế, đặt bàn chân rộng bằng vai ở giữa bàn đạp. Mở khóa an toàn, hạ bàn đạp đến khi gối gập khoảng 90 độ mà không nhấc mông, đẩy lên nhưng không khóa cứng khớp gối.",
            [InjuryCatalog.KneeInjury, InjuryCatalog.LowerBack, InjuryCatalog.HipPain]),
        new("EX-SMITH-LUNGE", "Chùng chân trên máy Smith (Split Squat)", "EQ-SMITH-01", MuscleGroup.Legs, [MuscleGroup.Core], ExerciseDifficulty.Intermediate,
            "Đứng chân trước chân sau dưới thanh ray máy Smith, đặt thanh lên cầu vai trên. Xoay mở chốt khóa, hạ gối sau xuống gần sát sàn giữ thân thẳng, đẩy qua gót chân trước đứng lên.",
            [InjuryCatalog.KneeInjury, InjuryCatalog.AnkleSprain]),
        new("EX-LEG-CURL", "Móc đùi sau nằm (Lying Leg Curl)", "EQ-LEGCURL-01", MuscleGroup.Legs, [], ExerciseDifficulty.Beginner,
            "Nằm sấp lên đệm máy, chỉnh đệm tròn nằm ngay trên gót chân. Bám chắc tay cầm, giữ hông áp sát ghế và gập gối kéo đệm về phía mông, hạ chậm kiểm soát.",
            [InjuryCatalog.KneeInjury]),
        new("EX-RDL-DB", "Kéo tạ đơn thẳng chân (Romanian Deadlift)", "EQ-DB-01", MuscleGroup.Legs, [MuscleGroup.Back, MuscleGroup.Core], ExerciseDifficulty.Intermediate,
            "Đứng thẳng cầm hai tạ đơn sát mặt trước đùi, gối hơi chùng cố định. Đẩy hông ra sau, trượt tạ dọc chân giữ lưng phẳng đến khi căng đùi sau, rồi siết mông đẩy hông đứng lên.",
            [InjuryCatalog.LowerBack, InjuryCatalog.HipPain]),

        // Ngực (5)
        new("EX-BB-BENCH", "Đẩy ngực ngang thanh đòn (Barbell Bench Press)", "EQ-BENCH-01", MuscleGroup.Chest, [MuscleGroup.Shoulders, MuscleGroup.Arms], ExerciseDifficulty.Intermediate,
            "Nằm ngửa trên ghế, mắt thẳng dưới thanh đòn, ép nhẹ bả vai xuống ghế và giữ hai bàn chân đặt vững trên sàn. Nắm thanh rộng hơn vai, hạ thanh chạm nhẹ ngang giữa ngực rồi đẩy thẳng lên.",
            [InjuryCatalog.ShoulderImpingement, InjuryCatalog.WristStrain, InjuryCatalog.ElbowTendonitis]),
        new("EX-DB-INCLINE", "Đẩy ngực trên tạ đơn (Incline Dumbbell Press)", "EQ-DB-01", MuscleGroup.Chest, [MuscleGroup.Shoulders, MuscleGroup.Arms], ExerciseDifficulty.Beginner,
            "Chỉnh ghế nghiêng 30–45 độ. Ngồi vững ép bả vai, giữ cổ tay thẳng với cẳng tay, hạ hai tạ đơn ngang ngực trên với góc khuỷu tay khoảng 45–60 độ rồi đẩy lên hội tụ.",
            [InjuryCatalog.ShoulderImpingement, InjuryCatalog.WristStrain]),
        new("EX-PEC-FLY", "Ép ngực trên máy (Pec Deck Fly)", "EQ-CHEST-01", MuscleGroup.Chest, [MuscleGroup.Shoulders], ExerciseDifficulty.Beginner,
            "Chỉnh ghế để tay cầm ngang tầm giữa ngực. Lưng áp sát đệm, khuỷu tay hơi cong nhẹ, ép hai tay vào giữa cảm nhận cơ ngực co tối đa rồi mở ra có kiểm soát.",
            [InjuryCatalog.ShoulderImpingement]),
        new("EX-CABLE-FLY", "Ép ngực kéo cáp (Cable Crossover Fly)", "EQ-CABLE-01", MuscleGroup.Chest, [MuscleGroup.Shoulders, MuscleGroup.Core], ExerciseDifficulty.Intermediate,
            "Chỉnh hai ròng rọc ngang vai hoặc cao hơn chút. Bước chân trước chân sau giữ thăng bằng, hơi nghiêng người, ôm hai tay cáp vào trước ngực giữ khuỷu tay cong cố định.",
            [InjuryCatalog.ShoulderImpingement]),
        new("EX-PUSHUP", "Hít đất cơ bản (Push-up)", null, MuscleGroup.Chest, [MuscleGroup.Arms, MuscleGroup.Core, MuscleGroup.Shoulders], ExerciseDifficulty.Beginner,
            "Chống hai tay rộng hơn vai một chút, thân người tạo đường thẳng từ đầu đến gót chân. Siết bụng và mông, hạ ngực gần sát sàn với khuỷu tay khép góc 45 độ rồi đẩy người lên.",
            [InjuryCatalog.WristStrain, InjuryCatalog.ShoulderImpingement, InjuryCatalog.ElbowTendonitis]),

        // Lưng (5)
        new("EX-LAT-PULLDOWN", "Kéo xô rộng tay (Lat Pulldown)", "EQ-LATPULL-01", MuscleGroup.Back, [MuscleGroup.Arms, MuscleGroup.Shoulders], ExerciseDifficulty.Beginner,
            "Khóa đùi chắc dưới đệm giữ. Nắm thanh kéo rộng hơn vai, hơi ngả lưng 10–15 độ, hạ vai và kéo thanh về sát ngực trên, siết cơ xô 1 giây rồi thả lên chậm rãi.",
            [InjuryCatalog.ShoulderImpingement, InjuryCatalog.ElbowTendonitis]),
        new("EX-SEATED-ROW", "Kéo lưng ngồi cáp (Seated Cable Row)", "EQ-ROW-01", MuscleGroup.Back, [MuscleGroup.Arms], ExerciseDifficulty.Beginner,
            "Đặt chân lên bàn đạp, gối hơi chùng, ngồi thẳng lưng. Kéo tay cầm về vùng bụng dưới đồng thời ép sát hai bả vai vào nhau, tránh đung đưa lưng dưới quá mức.",
            [InjuryCatalog.LowerBack, InjuryCatalog.ElbowTendonitis]),
        new("EX-CONV-DEADLIFT", "Kéo tạ đòn truyền thống (Conventional Deadlift)", "EQ-RACK-01", MuscleGroup.Back, [MuscleGroup.Legs, MuscleGroup.Core, MuscleGroup.FullBody], ExerciseDifficulty.Advanced,
            "Đặt thanh đòn trên sàn sát ống chân. Hạ hông, giữ ngực mở và lưng phẳng tuyệt đối, hít sâu gồng bụng rồi đạp chân đẩy sàn kết hợp duỗi hông kéo thanh sát người lên.",
            [InjuryCatalog.LowerBack, InjuryCatalog.KneeInjury, InjuryCatalog.HeartHypertension]),
        new("EX-DB-ROW", "Chèo tạ đơn một tay (One-Arm Dumbbell Row)", "EQ-DB-01", MuscleGroup.Back, [MuscleGroup.Arms, MuscleGroup.Core], ExerciseDifficulty.Beginner,
            "Chống một tay và một gối lên ghế phẳng, lưng giữ song song mặt sàn. Tay còn lại kéo tạ đơn sát hông theo đường cong về phía túi quần, kiểm soát lúc hạ xuống.",
            [InjuryCatalog.LowerBack, InjuryCatalog.WristStrain]),
        new("EX-SUPERMAN", "Nâng thân lưng dưới (Superman Hold)", null, MuscleGroup.Back, [MuscleGroup.Core], ExerciseDifficulty.Beginner,
            "Nằm sấp trên thảm, duỗi thẳng hai tay về trước. Siết lưng dưới và mông, nâng nhẹ ngực và hai chân khỏi mặt thảm giữ 2–3 giây, mắt nhìn xuống sàn giữ cổ thẳng.",
            [InjuryCatalog.LowerBack, InjuryCatalog.NeckCervical]),

        // Vai (4)
        new("EX-MACHINE-OHP", "Đẩy vai trên máy (Machine Shoulder Press)", "EQ-SHPRESS-01", MuscleGroup.Shoulders, [MuscleGroup.Arms], ExerciseDifficulty.Beginner,
            "Chỉnh ghế sao cho tay cầm ngang tai. Tựa lưng hoàn toàn vào đệm, đẩy hai tay thẳng lên qua đầu không khóa khuỷu tay, hạ chậm về ngang cằm.",
            [InjuryCatalog.ShoulderImpingement, InjuryCatalog.NeckCervical]),
        new("EX-BB-OHP", "Đẩy vai đứng thanh đòn (Overhead Press)", "EQ-RACK-01", MuscleGroup.Shoulders, [MuscleGroup.Arms, MuscleGroup.Core], ExerciseDifficulty.Intermediate,
            "Đứng thẳng rộng bằng hông, đỡ thanh đòn ngay trước xương quai xanh, siết mông và bụng giữ lưng không ưỡn. Đẩy thanh thẳng lên qua đầu, hạ về kiểm soát.",
            [InjuryCatalog.ShoulderImpingement, InjuryCatalog.LowerBack, InjuryCatalog.WristStrain]),
        new("EX-DB-LATERAL", "Bay vai ngang tạ đơn (Dumbbell Lateral Raise)", "EQ-DB-01", MuscleGroup.Shoulders, [], ExerciseDifficulty.Beginner,
            "Đứng thẳng hơi nghiêng thân nhẹ về trước, cầm cặp tạ nhẹ. Khuỷu tay hơi cong, nâng hai tay sang ngang lên tầm vai, không nhún cầu vai cổ rồi hạ chậm.",
            [InjuryCatalog.ShoulderImpingement, InjuryCatalog.NeckCervical]),
        new("EX-CABLE-FACEPULL", "Kéo cáp về mặt (Cable Face Pull)", "EQ-CABLE-01", MuscleGroup.Shoulders, [MuscleGroup.Back], ExerciseDifficulty.Beginner,
            "Chỉnh ròng rọc ngang mặt gắn dây thừng. Nắm dây hướng ngón cái về sau, kéo tách dây về hai bên tai và xoay ngoài vai, giữ 1 giây rồi thả chậm.",
            [InjuryCatalog.NeckCervical]),

        // Tay (4)
        new("EX-DB-CURL", "Cuốn tay trước tạ đơn (Dumbbell Biceps Curl)", "EQ-DB-01", MuscleGroup.Arms, [], ExerciseDifficulty.Beginner,
            "Đứng thẳng khép hai khuỷu tay sát hông. Giữ cổ tay thẳng, cuốn tạ lên ngang vai mà không đung đưa thân người, hạ xuống hoàn toàn có kiểm soát.",
            [InjuryCatalog.ElbowTendonitis, InjuryCatalog.WristStrain]),
        new("EX-CABLE-PUSHDOWN", "Đẩy cáp tay sau (Triceps Rope Pushdown)", "EQ-CABLE-01", MuscleGroup.Arms, [], ExerciseDifficulty.Beginner,
            "Chỉnh ròng rọc cao nhất gắn dây thừng. Khép chặt hai khuỷu tay bên sườn, đẩy dây xuống thẳng tay đồng thời tách nhẹ hai đầu dây, trở lên đến góc 90 độ.",
            [InjuryCatalog.ElbowTendonitis]),
        new("EX-HAMMER-CURL", "Cuốn búa tay trước (Hammer Curl)", "EQ-DB-01", MuscleGroup.Arms, [], ExerciseDifficulty.Beginner,
            "Cầm tạ đơn với hai lòng bàn tay hướng vào nhau (tư thế trung tính). Giữ khuỷu tay cố định, cuốn tạ lên vai rồi hạ chậm không thả rơi.",
            [InjuryCatalog.ElbowTendonitis]),
        new("EX-SMITH-CLOSE-GRIP", "Đẩy ngực hẹp tay trên máy Smith (Close-Grip Press)", "EQ-SMITH-01", MuscleGroup.Arms, [MuscleGroup.Chest, MuscleGroup.Shoulders], ExerciseDifficulty.Intermediate,
            "Nằm trên ghế phẳng đặt dưới máy Smith, nắm thanh rộng bằng vai. Khép khuỷu tay sát thân khi hạ thanh về ngực dưới, đẩy thẳng lên tập trung tay sau.",
            [InjuryCatalog.WristStrain, InjuryCatalog.ElbowTendonitis, InjuryCatalog.ShoulderImpingement]),

        // Cơ bụng / Core (4)
        new("EX-PLANK", "Plank giữ thân chuẩn (Forearm Plank)", null, MuscleGroup.Core, [MuscleGroup.Shoulders], ExerciseDifficulty.Beginner,
            "Chống hai cẳng tay vuông góc dưới vai, hai chân duỗi thẳng. Siết bụng, mông và đùi để lưng giữ thẳng tự nhiên, không võng thắt lưng, hít thở đều.",
            [InjuryCatalog.LowerBack, InjuryCatalog.ShoulderImpingement]),
        new("EX-CABLE-CRUNCH", "Gập bụng kéo cáp (Cable Crunch)", "EQ-CABLE-01", MuscleGroup.Core, [], ExerciseDifficulty.Intermediate,
            "Quỳ trên thảm đối diện ròng rọc cao, nắm dây thừng sát hai bên thái dương. Cố định hông, cuộn tròn đốt sống ngực kéo khuỷu tay hướng về đầu gối rồi trở về chậm.",
            [InjuryCatalog.LowerBack, InjuryCatalog.NeckCervical]),
        new("EX-DEAD-BUG", "Chết bọ kiểm soát lõi (Dead Bug)", null, MuscleGroup.Core, [], ExerciseDifficulty.Beginner,
            "Nằm ngửa giơ hai tay thẳng trần và gối gập 90 độ. Ép sát vùng thắt lưng xuống thảm, duỗi đồng thời tay phải và chân trái đối bên chậm rãi rồi đổi bên.",
            [InjuryCatalog.HipPain]),
        new("EX-SIDE-PLANK", "Plank nghiêng (Side Plank)", null, MuscleGroup.Core, [MuscleGroup.Shoulders], ExerciseDifficulty.Beginner,
            "Nằm nghiêng chống cẳng tay ngay dưới vai, hai chân xếp chồng hoặc so le. Nâng hông lên giữ thân thẳng một đường từ vai đến cổ chân, đổi bên đều nhau.",
            [InjuryCatalog.ShoulderImpingement, InjuryCatalog.HipPain]),

        // Cardio (4)
        new("EX-TREAD-WALK", "Đi bộ dốc trên máy chạy (Incline Treadmill Walk)", "EQ-TREAD-01", MuscleGroup.Cardio, [MuscleGroup.Legs], ExerciseDifficulty.Beginner,
            "Gài kẹp an toàn vào áo. Khởi động tốc độ 3.5 km/h trong 2 phút, sau đó nâng độ dốc 6–10% và tốc độ 4.5–5.5 km/h. Không bám chặt tay vịn, đánh tay tự nhiên.",
            [InjuryCatalog.AnkleSprain]),
        new("EX-TREAD-HIIT", "Chạy biến tốc cường độ cao (Treadmill HIIT)", "EQ-TREAD-01", MuscleGroup.Cardio, [MuscleGroup.Legs, MuscleGroup.FullBody], ExerciseDifficulty.Advanced,
            "Khởi động kỹ 5 phút trước khi chạy. Luân phiên 30 giây chạy nhanh và 60 giây đi bộ phục hồi. Dừng ngay nếu chóng mặt, đau ngực hoặc hụt hơi bất thường.",
            [InjuryCatalog.KneeInjury, InjuryCatalog.AnkleSprain, InjuryCatalog.HeartHypertension]),
        new("EX-BIKE-ENDURANCE", "Đạp xe bền nhịp vừa (Spinning Endurance Ride)", "EQ-BIKE-01", MuscleGroup.Cardio, [MuscleGroup.Legs], ExerciseDifficulty.Beginner,
            "Chỉnh yên xe ngang hông khi đứng cạnh để gối hơi chùng nhẹ ở đáy vòng đạp. Chỉnh kháng lực vừa phải, duy trì nhịp đạp ổn định 70–90 vòng/phút.",
            [InjuryCatalog.KneeInjury]),
        new("EX-OLDMILL-JOG", "Chạy bộ cơ truyền thống (Manual Jog)", "EQ-OLDMILL-01", MuscleGroup.Cardio, [MuscleGroup.Legs], ExerciseDifficulty.Beginner,
            "Thiết bị đã ngừng sử dụng, vui lòng chuyển sang máy chạy bộ EQ-TREAD-01 tại khu Cardio.",
            [InjuryCatalog.KneeInjury, InjuryCatalog.AnkleSprain, InjuryCatalog.HeartHypertension]),

        // Toàn thân (3)
        new("EX-BURPEE", "Bật nhảy toàn thân (Burpee)", null, MuscleGroup.FullBody, [MuscleGroup.Cardio, MuscleGroup.Chest, MuscleGroup.Legs, MuscleGroup.Core], ExerciseDifficulty.Advanced,
            "Đứng thẳng, ngồi xổm chống tay xuống sàn, bật hai chân ra sau về tư thế plank, thu chân nhanh về sát tay rồi bật nhảy vươn tay lên cao. Tiếp đất mềm bằng mũi chân.",
            [InjuryCatalog.KneeInjury, InjuryCatalog.AnkleSprain, InjuryCatalog.WristStrain, InjuryCatalog.HeartHypertension]),
        new("EX-BW-SQUAT-HOLD", "Squat không tạ (Bodyweight Squat)", null, MuscleGroup.FullBody, [MuscleGroup.Legs, MuscleGroup.Core], ExerciseDifficulty.Beginner,
            "Đứng chân rộng bằng vai, hai tay đưa trước ngực giữ thăng bằng. Đẩy hông ra sau, hạ gối theo hướng mũi chân giữ lưng thẳng, đứng lên siết nhẹ mông.",
            [InjuryCatalog.KneeInjury, InjuryCatalog.HipPain]),
        new("EX-GOOD-MORNING", "Gập hông thanh đòn (Good Morning)", "EQ-RACK-01", MuscleGroup.FullBody, [MuscleGroup.Back, MuscleGroup.Legs, MuscleGroup.Core], ExerciseDifficulty.Advanced,
            "Đặt thanh đòn nhẹ lên cầu vai sau, gối hơi chùng. Giữ lưng phẳng hoàn toàn, đẩy hông ra sau cúi gập thân trên đến khi căng đùi sau rồi siết mông nâng thân lên.",
            [InjuryCatalog.LowerBack, InjuryCatalog.NeckCervical, InjuryCatalog.HipPain])
    ];

    private static readonly FoodSeedItem[] FoodSeeds =
    [
        // Bữa sáng & Bún / Phở / Bánh mì / Xôi / Cháo truyền thống Việt Nam
        new("FOOD-PHO-BO-TAI", "Phở bò tái nạm nước trong", "1 tô vừa (500ml)", 430m, 26.0m, 56.0m, 10.5m, ["breakfast", "lunch"], false),
        new("FOOD-BANH-MI-TRUNG", "Bánh mì trứng ốp la dưa leo", "1 ổ vừa", 340m, 15.0m, 42.0m, 11.5m, ["breakfast"], false),
        new("FOOD-BUN-GA-NUONG", "Bún thịt gà nướng sả rau sống", "1 tô (380g)", 415m, 30.0m, 50.0m, 9.5m, ["breakfast", "lunch"], false),
        new("FOOD-CHAO-YEN-MACH-GA", "Cháo gà xé hành ngò", "1 tô (350ml)", 295m, 25.0m, 34.0m, 6.0m, ["breakfast", "dinner"], false),
        new("FOOD-YEN-MACH", "Xôi đỗ xanh ruốc gà", "1 gói nhỏ (160g)", 330m, 13.0m, 54.0m, 6.5m, ["breakfast"], false),
        new("FOOD-TRUNG-GA-LUOC", "Trứng gà ta luộc chấm muối tiêu chanh", "2 quả (100g)", 155m, 12.6m, 1.2m, 10.6m, ["breakfast", "snack"], true),

        // Bữa trưa & Bữa tối gia đình Việt Nam giàu đạm
        new("FOOD-COM-TRANG", "Cơm tấm sườn nướng nạc bì đồ chua", "1 dĩa vừa", 560m, 34.0m, 68.0m, 15.5m, ["lunch"], false),
        new("FOOD-COM-GAO-LUT", "Cơm gạo lứt ức gà áp chảo bông cải", "1 phần (350g)", 420m, 36.0m, 48.0m, 8.5m, ["lunch", "dinner"], false),
        new("FOOD-UC-GA-LUOC", "Ức gà ta luộc lá chanh", "1 dĩa (150g)", 245m, 45.0m, 0.0m, 5.4m, ["lunch", "dinner"], false),
        new("FOOD-BO-XAO-BONG-CAI", "Thịt bò xào bông cải xanh tỏi", "1 dĩa (220g)", 265m, 27.0m, 11.0m, 12.0m, ["lunch", "dinner"], false),
        new("FOOD-CA-BASA-NUONG", "Cá basa kho tộ ít đường kèm cơm trắng", "1 phần (320g)", 465m, 29.0m, 52.0m, 14.0m, ["lunch", "dinner"], false),
        new("FOOD-CA-HOI-AP-CHAO", "Cá diêu hồng hấp gừng hành rau luộc", "1 phần (250g)", 260m, 32.0m, 6.0m, 11.0m, ["lunch", "dinner"], false),
        new("FOOD-TOM-HAP", "Tôm sú hấp sả gừng", "1 dĩa (150g)", 150m, 34.0m, 1.0m, 1.2m, ["lunch", "dinner"], false),
        new("FOOD-DAU-HU-NON", "Đậu hũ sốt cà chua thịt băm", "1 dĩa (220g)", 235m, 18.0m, 10.0m, 13.5m, ["lunch", "dinner"], false),
        new("FOOD-RAU-CU-LUOC", "Canh cải xanh thịt bằm & rau củ luộc", "1 tô + đĩa nhỏ", 135m, 11.0m, 14.0m, 3.8m, ["lunch", "dinner"], false),
        new("FOOD-WHEY-PROTEIN", "Bún bò Huế nạc bắp bò ít mỡ", "1 tô vừa", 475m, 31.0m, 58.0m, 12.5m, ["breakfast", "lunch", "dinner"], false),

        // Bữa phụ chiều lành mạnh quen thuộc với người Việt (IsSnackAllowed = true)
        new("FOOD-KHOAI-LANG-LUOC", "Khoai lang mật luộc", "1 củ vừa (160g)", 140m, 2.5m, 32.0m, 0.3m, ["breakfast", "snack"], true),
        new("FOOD-CHUOI-CHIN", "Chuối tiêu chín Việt Nam", "2 quả vừa (200g)", 175m, 2.2m, 44.0m, 0.6m, ["breakfast", "snack"], true),
        new("FOOD-SUA-DAU-NANH", "Sữa đậu nành tươi lá dứa ít đường", "1 ly (250ml)", 105m, 8.5m, 9.0m, 3.8m, ["breakfast", "snack"], true),
        new("FOOD-SUA-CHUA-HY-LAP", "Sữa chua ít đường hạt chia dâu tươi", "1 hũ (120g)", 125m, 7.5m, 14.0m, 4.2m, ["snack"], true),
        new("FOOD-BO-MIENG-TUOI", "Bơ sáp Đắk Lắk cắt lát", "1/2 quả (100g)", 160m, 2.0m, 8.5m, 14.7m, ["breakfast", "snack"], true),
        new("FOOD-TAO-XANH", "Ổi lê giòn cắt múi", "1 quả vừa (200g)", 136m, 5.0m, 28.0m, 1.8m, ["snack"], true),
        new("FOOD-HAT-DIEU", "Hạt điều Bình Phước rang mộc", "1 nắm nhỏ (28g)", 155m, 5.2m, 8.5m, 12.0m, ["snack"], true),
        new("FOOD-HANH-NHAN", "Bắp nếp luộc nóng", "1 trái vừa (160g)", 172m, 5.4m, 36.0m, 2.1m, ["breakfast", "snack"], true),

        // Món Eat Clean — Bữa sáng giàu đạm & tinh bột chậm
        new("FOOD-EC-BANH-MI-BO-TRUNG", "Bánh mì nguyên cám bơ nghiền trứng chần", "2 lát + 2 trứng (220g)", 395m, 20.0m, 32.0m, 20.5m, ["breakfast"], false),
        new("FOOD-EC-OP-LA-TRONG-TRANG", "Trứng cuộn lòng trắng rau bina & nấm", "1 phần (220g)", 230m, 26.0m, 9.0m, 9.5m, ["breakfast", "dinner"], false),
        new("FOOD-EC-BANH-KEP-YEN-MACH", "Bánh kếp yến mạch chuối mật ong nguyên chất", "3 miếng vừa (210g)", 320m, 15.0m, 49.0m, 7.0m, ["breakfast"], false),

        // Món Eat Clean — Bữa trưa & Bữa tối tăng cơ giảm mỡ
        new("FOOD-EC-CA-HOI-MANG-TAY", "Cá hồi Na Uy áp chảo măng tây & khoai lang", "1 phần (340g)", 485m, 38.0m, 34.0m, 21.5m, ["lunch", "dinner"], false),
        new("FOOD-EC-UC-GA-SOT-TIEU", "Ức gà nướng tiêu đen cơm gạo lứt & đậu que", "1 phần (360g)", 440m, 42.0m, 48.0m, 8.5m, ["lunch", "dinner"], false),
        new("FOOD-EC-BO-AP-CHAO-KHOAI", "Thăn bò áp chảo khoai lang nướng & xà lách", "1 phần (350g)", 465m, 40.0m, 41.0m, 15.5m, ["lunch", "dinner"], false),
        new("FOOD-EC-SALAD-UC-GA-BO", "Salad ức gà nướng quả bơ & sốt mè rang", "1 tô lớn (300g)", 375m, 36.0m, 16.0m, 18.5m, ["lunch", "dinner"], false),
        new("FOOD-EC-SALAD-CA-NGU", "Salad cá ngừ ngâm nước trứng luộc & cà chua bi", "1 tô lớn (290g)", 310m, 35.0m, 14.0m, 12.5m, ["lunch", "dinner"], false),
        new("FOOD-EC-CA-RO-PHI-NUONG", "Phi lê cá rô phi nướng chanh thảo mộc & bông cải", "1 phần (300g)", 295m, 39.0m, 15.0m, 8.5m, ["lunch", "dinner"], false),
        new("FOOD-EC-POKE-CA-HOI-BO", "Cơm gạo lứt Poke cá hồi, đậu nành Nhật & dưa leo", "1 tô (340g)", 470m, 33.0m, 49.0m, 15.5m, ["lunch", "dinner"], false),

        // Món Eat Clean — Bữa phụ sạch hỗ trợ phục hồi cơ (IsSnackAllowed = true)
        new("FOOD-EC-SUA-CHUA-GRANOLA", "Sữa chua Hy Lạp không đường hạt Granola & việt quất", "1 hũ (180g)", 215m, 16.0m, 24.0m, 6.0m, ["breakfast", "snack"], true),
        new("FOOD-EC-BANH-GAO-BO-DAU", "Bánh gạo lứt phết bơ đậu phộng & chuối lát", "2 bánh (95g)", 210m, 7.5m, 27.0m, 8.0m, ["snack"], true),
        new("FOOD-EC-DAU-NANH-EDAMAME", "Đậu nành Nhật Edamame luộc muối biển", "1 chén (150g)", 185m, 17.5m, 14.0m, 6.5m, ["snack"], true),

        // Món Eat Clean mở rộng — Bữa sáng, Trưa, Tối & Sinh tố phục hồi
        new("FOOD-EC-YEN-MACH-CHIA", "Yến mạch ngâm qua đêm hạt chia & chuối", "1 hũ (260g)", 335m, 14.0m, 48.0m, 9.5m, ["breakfast", "snack"], true),
        new("FOOD-EC-MI-NGUYEN-CAM-TOM", "Mì Ý nguyên cám tôm áp chảo sốt cà chua", "1 dĩa (340g)", 430m, 34.0m, 54.0m, 8.5m, ["lunch"], false),
        new("FOOD-EC-SMOOTHIE-WHEY", "Sinh tố Whey Protein chuối & bơ đậu phộng", "1 ly (350ml)", 285m, 28.0m, 26.0m, 7.5m, ["breakfast", "snack"], true),
        new("FOOD-EC-WRAP-UC-GA", "Bánh cuộn Tortilla nguyên cám ức gà & rau củ", "1 cuộn lớn (260g)", 360m, 32.0m, 38.0m, 8.5m, ["breakfast", "lunch"], false),
        new("FOOD-EC-CA-THU-NUONG-QUINOA", "Cá thu nướng áp chảo hạt diêm mạch Quinoa & rau củ", "1 phần (330g)", 455m, 36.0m, 38.0m, 17.5m, ["lunch", "dinner"], false),
        new("FOOD-EC-SUP-BI-DO-UC-GA", "Súp bí đỏ kem nhẹ ức gà xé & hạt bí", "1 tô (320ml)", 275m, 27.0m, 26.0m, 7.0m, ["breakfast", "dinner"], false),

        // Món Việt Nam lành mạnh mở rộng — Bún, Phở, Hủ tiếu, Gỏi cuốn & Hải sản
        new("FOOD-VN-GOI-CUON-TOM-THIT", "Gỏi cuốn tôm thịt nạc rau thơm chấm tương đậu", "3 cuốn (240g)", 265m, 22.0m, 33.0m, 5.0m, ["breakfast", "lunch", "dinner", "snack"], true),
        new("FOOD-VN-HU-TIEU-NAM-VANG", "Hủ tiếu Nam Vang tôm thịt nạc nước trong", "1 tô vừa (480ml)", 420m, 27.0m, 56.0m, 9.5m, ["breakfast", "lunch"], false),
        new("FOOD-VN-PHO-GA-TA", "Phở gà ta thịt ức không da nước thanh", "1 tô vừa (500ml)", 385m, 30.0m, 52.0m, 6.5m, ["breakfast", "lunch"], false),
        new("FOOD-VN-BUN-CHA-HA-NOI", "Bún chả thịt nạc vai nướng than rau sống", "1 phần (400g)", 475m, 31.0m, 58.0m, 13.0m, ["lunch", "dinner"], false),
        new("FOOD-VN-CANH-CHUA-CA-LOC", "Canh chua cá lóc bông điên điển kèm cơm gạo lứt", "1 tô + 1 chén cơm (420g)", 390m, 32.0m, 51.0m, 6.5m, ["lunch", "dinner"], false),
        new("FOOD-VN-MI-QUANG-GA", "Mì Quảng ức gà ta trứng cút rau sống", "1 tô vừa (400g)", 450m, 31.0m, 55.0m, 11.5m, ["breakfast", "lunch"], false),
        new("FOOD-VN-MUC-HAP-GUNG", "Mực ống hấp gừng sả chấm mắm gừng & rau luộc", "1 dĩa (220g)", 205m, 33.0m, 10.0m, 3.5m, ["lunch", "dinner"], false),

        // Món Chay / Đạm thực vật lành mạnh
        new("FOOD-VG-DAU-HU-AP-CHAO-NAM", "Đậu hũ non áp chảo nấm đông cô & cải thìa", "1 dĩa (280g)", 245m, 20.0m, 17.0m, 10.5m, ["lunch", "dinner"], false),
        new("FOOD-VG-COM-GAO-LUT-TEMPEH", "Cơm gạo lứt Tempeh áp chảo bông cải & cà rốt", "1 phần (340g)", 425m, 25.0m, 52.0m, 13.0m, ["lunch", "dinner"], false),
        new("FOOD-VG-SALAD-DAU-GA-QUINOA", "Salad đậu gà Địa Trung Hải, Quinoa & dưa leo", "1 tô lớn (310g)", 350m, 15.0m, 48.0m, 11.0m, ["lunch", "dinner"], false),
        new("FOOD-VG-CHAO-YEN-MACH-NAM", "Cháo yến mạch nấm hương đậu hũ băm", "1 tô (340ml)", 260m, 14.0m, 38.0m, 5.5m, ["breakfast", "dinner"], false),
        new("FOOD-VG-MIEN-TRON-NAM-RAU", "Miến dong trộn nấm bào ngư, đậu hũ & rau củ", "1 tô (330g)", 320m, 14.5m, 51.0m, 6.5m, ["lunch", "dinner"], false),

        // Bữa phụ tăng cơ / Pre-Post Workout sạch (IsSnackAllowed = true)
        new("FOOD-SN-THANH-PROTEIN-YMC", "Thanh năng lượng yến mạch hạnh nhân giàu đạm", "1 thanh (60g)", 230m, 18.0m, 22.0m, 7.5m, ["snack"], true),
        new("FOOD-SN-TAO-BO-HANH-NHAN", "Táo đỏ giòn cắt lát chấm bơ hạnh nhân", "1 quả + 1 muỗng bơ (195g)", 195m, 4.0m, 26.0m, 8.5m, ["breakfast", "snack"], true),
        new("FOOD-SN-TRUNG-CUT-LUOC", "Trứng cút luộc chấm muối tiêu chanh", "8 quả (80g)", 130m, 10.5m, 0.8m, 9.0m, ["snack"], true),
        new("FOOD-SN-PHOMAI-COTTAGE-DAU", "Phô mai tươi Cottage dâu tây & hạt chia", "1 hũ (160g)", 175m, 18.0m, 14.0m, 5.0m, ["breakfast", "snack"], true),
        new("FOOD-SN-SUA-TUOI-KHONG-DUONG", "Sữa tươi tách béo không đường & hạt óc chó", "1 ly 250ml + 15g hạt", 195m, 10.5m, 14.0m, 10.5m, ["breakfast", "snack"], true)
    ];

    private static readonly HashSet<string> SeededFoodCodeSet = new(
        FoodSeeds.Select(f => f.Code),
        StringComparer.OrdinalIgnoreCase);

    public static string GetDefaultVideoUrl(string code) =>
        $"/videos/exercises/{code.Trim().ToLowerInvariant()}.mp4";

    public static string GetDefaultThumbnailUrl(string code) =>
        $"/videos/exercises/{code.Trim().ToLowerInvariant()}.jpg";

    public static string GetDefaultFoodImageUrl(string code) =>
        $"/images/foods/{code.Trim().ToLowerInvariant()}.jpg";

    public static string? TryGetDefaultFoodImageUrl(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var trimmed = code.Trim();
        return SeededFoodCodeSet.Contains(trimmed)
            ? GetDefaultFoodImageUrl(trimmed)
            : null;
    }

    public static async Task SeedAsync(
        IServiceProvider serviceProvider,
        ILogger? logger = null,
        CancellationToken ct = default)
    {
        using var scope = serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SmartFitnessDbContext>();
        await SeedAsync(dbContext, logger, ct);
    }

    public static async Task SeedAsync(
        SmartFitnessDbContext dbContext,
        ILogger? logger = null,
        CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;

        // 1. Seed 14 GymEquipment (idempotent theo Code)
        var existingEquipment = await dbContext.GymEquipments
            .ToDictionaryAsync(e => e.Code, StringComparer.OrdinalIgnoreCase, ct);

        var addedEquipment = 0;
        foreach (var seed in EquipmentSeeds)
        {
            if (existingEquipment.ContainsKey(seed.Code))
            {
                continue;
            }

            var entity = new GymEquipment
            {
                Id = Guid.NewGuid(),
                Code = seed.Code,
                Name = seed.Name,
                Zone = seed.Zone,
                Description = seed.Description,
                Status = seed.Status,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };
            dbContext.GymEquipments.Add(entity);
            existingEquipment[seed.Code] = entity;
            addedEquipment++;
        }

        if (addedEquipment > 0)
        {
            await dbContext.SaveChangesAsync(ct);
        }

        // 2. Seed 35 Exercise + Contraindications (idempotent theo Code; backfill media mặc định nếu đang NULL)
        var existingExercises = await dbContext.Exercises
            .ToDictionaryAsync(e => e.Code, StringComparer.OrdinalIgnoreCase, ct);

        var addedExercises = 0;
        var backfilledMedia = 0;
        foreach (var seed in ExerciseSeeds)
        {
            if (existingExercises.TryGetValue(seed.Code, out var existingExercise))
            {
                var changed = false;
                if (string.IsNullOrWhiteSpace(existingExercise.VideoUrl))
                {
                    existingExercise.VideoUrl = GetDefaultVideoUrl(seed.Code);
                    changed = true;
                }
                if (string.IsNullOrWhiteSpace(existingExercise.ThumbnailUrl))
                {
                    existingExercise.ThumbnailUrl = GetDefaultThumbnailUrl(seed.Code);
                    changed = true;
                }
                if (changed)
                {
                    existingExercise.UpdatedAt = nowUtc;
                    backfilledMedia++;
                }
                continue;
            }

            Guid? equipmentId = null;
            if (seed.EquipmentCode is not null && existingEquipment.TryGetValue(seed.EquipmentCode, out var equipment))
            {
                equipmentId = equipment.Id;
            }

            var exerciseId = Guid.NewGuid();
            var exercise = new Exercise
            {
                Id = exerciseId,
                Code = seed.Code,
                Name = seed.Name,
                EquipmentId = equipmentId,
                PrimaryMuscle = seed.PrimaryMuscle,
                SecondaryMusclesJson = JsonSerializer.Serialize(
                    seed.SecondaryMuscles.Select(m => m.ToString()).ToArray(),
                    JsonOptions),
                Difficulty = seed.Difficulty,
                SetupGuide = seed.SetupGuide,
                VideoUrl = GetDefaultVideoUrl(seed.Code),
                ThumbnailUrl = GetDefaultThumbnailUrl(seed.Code),
                IsActive = true,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };

            foreach (var injuryCode in seed.Contraindications.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                exercise.Contraindications.Add(new ExerciseContraindication
                {
                    ExerciseId = exerciseId,
                    InjuryCode = injuryCode.ToUpperInvariant()
                });
            }

            dbContext.Exercises.Add(exercise);
            existingExercises[seed.Code] = exercise;
            addedExercises++;
        }

        if (addedExercises > 0 || backfilledMedia > 0)
        {
            await dbContext.SaveChangesAsync(ct);
        }

        // 3. Seed / đồng bộ 60 FoodItem (Món Việt + Eat Clean + Đạm thực vật + Bữa phụ tăng cơ; idempotent theo Code + backfill ImageUrl mặc định)
        var existingFoods = await dbContext.FoodItems
            .ToDictionaryAsync(f => f.Code, StringComparer.OrdinalIgnoreCase, ct);

        var addedFoods = 0;
        var updatedFoods = 0;
        foreach (var seed in FoodSeeds)
        {
            var expectedTagsJson = JsonSerializer.Serialize(seed.MealTags, JsonOptions);
            var defaultImageUrl = GetDefaultFoodImageUrl(seed.Code);

            if (existingFoods.TryGetValue(seed.Code, out var existingFood))
            {
                var changed = false;
                if (existingFood.Name != seed.Name)
                {
                    existingFood.Name = seed.Name;
                    changed = true;
                }
                if (existingFood.ServingUnit != seed.ServingUnit)
                {
                    existingFood.ServingUnit = seed.ServingUnit;
                    changed = true;
                }
                if (existingFood.Calories != seed.Calories)
                {
                    existingFood.Calories = seed.Calories;
                    changed = true;
                }
                if (existingFood.ProteinG != seed.ProteinG)
                {
                    existingFood.ProteinG = seed.ProteinG;
                    changed = true;
                }
                if (existingFood.CarbG != seed.CarbG)
                {
                    existingFood.CarbG = seed.CarbG;
                    changed = true;
                }
                if (existingFood.FatG != seed.FatG)
                {
                    existingFood.FatG = seed.FatG;
                    changed = true;
                }
                if (existingFood.MealTagsJson != expectedTagsJson)
                {
                    existingFood.MealTagsJson = expectedTagsJson;
                    changed = true;
                }
                if (existingFood.IsSnackAllowed != seed.IsSnackAllowed)
                {
                    existingFood.IsSnackAllowed = seed.IsSnackAllowed;
                    changed = true;
                }
                if (string.IsNullOrWhiteSpace(existingFood.ImageUrl))
                {
                    existingFood.ImageUrl = defaultImageUrl;
                    changed = true;
                }

                if (changed)
                {
                    updatedFoods++;
                }

                continue;
            }

            var createdFood = new FoodItem
            {
                Id = Guid.NewGuid(),
                Code = seed.Code,
                Name = seed.Name,
                ServingUnit = seed.ServingUnit,
                Calories = seed.Calories,
                ProteinG = seed.ProteinG,
                CarbG = seed.CarbG,
                FatG = seed.FatG,
                MealTagsJson = expectedTagsJson,
                IsSnackAllowed = seed.IsSnackAllowed,
                ImageUrl = defaultImageUrl,
                IsActive = true,
                CreatedAt = nowUtc
            };
            dbContext.FoodItems.Add(createdFood);
            existingFoods[seed.Code] = createdFood;
            addedFoods++;
        }

        if (addedFoods > 0 || updatedFoods > 0)
        {
            await dbContext.SaveChangesAsync(ct);
        }

        logger?.LogInformation(
            "Đã đồng bộ dữ liệu mẫu lõi: +{Equipment} thiết bị, +{Exercises} bài tập, +{Foods} thực phẩm.",
            addedEquipment,
            addedExercises,
            addedFoods);
    }
}
