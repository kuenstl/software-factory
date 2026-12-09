using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameBuildAgentExecutor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // REQ-032 AC7: the TeamCity executor became the build-agent executor; planned runs keep working.
            migrationBuilder.Sql("UPDATE \"Runs\" SET \"Executor\" = 'build-agent' WHERE \"Executor\" = 'teamcity';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE \"Runs\" SET \"Executor\" = 'teamcity' WHERE \"Executor\" = 'build-agent';");
        }
    }
}
