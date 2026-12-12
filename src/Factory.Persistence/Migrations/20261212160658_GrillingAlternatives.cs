using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <summary>
    /// The alternatives of a grilling question (ADR-0087) live in the Answers JSON column: no schema change,
    /// but clarifications saved before get an empty list, which EF Core would otherwise load as null.
    /// </summary>
    public partial class GrillingAlternatives : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var list in new[] { "Clarifications", "Round" })
            {
                migrationBuilder.Sql(
                    $"UPDATE Refinements SET Answers = json_set(Answers, '$.{list}', " +
                    $"(SELECT json_group_array(json(q)) FROM (SELECT json_insert(value, '$.Alternatives', json('[]')) AS q " +
                    $"FROM json_each(Refinements.Answers, '$.{list}') ORDER BY key))) " +
                    $"WHERE Answers IS NOT NULL AND json_type(Answers, '$.{list}') = 'array';");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var list in new[] { "Clarifications", "Round" })
            {
                migrationBuilder.Sql(
                    $"UPDATE Refinements SET Answers = json_set(Answers, '$.{list}', " +
                    $"(SELECT json_group_array(json(q)) FROM (SELECT json_remove(value, '$.Alternatives') AS q " +
                    $"FROM json_each(Refinements.Answers, '$.{list}') ORDER BY key))) " +
                    $"WHERE Answers IS NOT NULL AND json_type(Answers, '$.{list}') = 'array';");
            }
        }
    }
}
