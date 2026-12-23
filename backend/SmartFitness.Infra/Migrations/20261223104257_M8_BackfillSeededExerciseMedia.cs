using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M8_BackfillSeededExerciseMedia : Migration
    {
        private const string SeededCodesSql = """
            'EX-BB-SQUAT', 'EX-FRONT-SQUAT', 'EX-LEG-PRESS', 'EX-SMITH-LUNGE', 'EX-LEG-CURL', 'EX-RDL-DB',
            'EX-BB-BENCH', 'EX-DB-INCLINE', 'EX-PEC-FLY', 'EX-CABLE-FLY', 'EX-PUSHUP',
            'EX-LAT-PULLDOWN', 'EX-SEATED-ROW', 'EX-CONV-DEADLIFT', 'EX-DB-ROW', 'EX-SUPERMAN',
            'EX-MACHINE-OHP', 'EX-BB-OHP', 'EX-DB-LATERAL', 'EX-CABLE-FACEPULL',
            'EX-DB-CURL', 'EX-CABLE-PUSHDOWN', 'EX-HAMMER-CURL', 'EX-SMITH-CLOSE-GRIP',
            'EX-PLANK', 'EX-CABLE-CRUNCH', 'EX-DEAD-BUG', 'EX-SIDE-PLANK',
            'EX-TREAD-WALK', 'EX-TREAD-HIIT', 'EX-BIKE-ENDURANCE', 'EX-OLDMILL-JOG',
            'EX-BURPEE', 'EX-BW-SQUAT-HOLD', 'EX-GOOD-MORNING'
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                UPDATE exercises
                SET video_url = '/videos/exercises/' || LOWER(code) || '.mp4'
                WHERE video_url IS NULL AND code IN ({SeededCodesSql});
                """);

            migrationBuilder.Sql($"""
                UPDATE exercises
                SET thumbnail_url = '/videos/exercises/' || LOWER(code) || '.jpg'
                WHERE thumbnail_url IS NULL AND code IN ({SeededCodesSql});
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                UPDATE exercises
                SET video_url = NULL
                WHERE video_url LIKE '/videos/exercises/%' AND code IN ({SeededCodesSql});
                """);

            migrationBuilder.Sql($"""
                UPDATE exercises
                SET thumbnail_url = NULL
                WHERE thumbnail_url LIKE '/videos/exercises/%' AND code IN ({SeededCodesSql});
                """);
        }
    }
}
