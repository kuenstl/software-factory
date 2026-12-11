using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <summary>
    /// Clarifications and the open round (REQ-002 AC16-AC20) live in the Answers JSON column: no schema
    /// change, but refinements saved before get empty lists, which EF Core would otherwise load as null.
    /// </summary>
    public partial class GrillingClarifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE Refinements SET Answers = json_insert(Answers, '$.Clarifications', json('[]'), '$.Round', json('[]'), '$.Rounds', 0) " +
                "WHERE Answers IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE Refinements SET Answers = json_remove(Answers, '$.Clarifications', '$.Round', '$.Rounds') WHERE Answers IS NOT NULL;");
        }
    }
}
