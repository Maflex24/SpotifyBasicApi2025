using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SpotifyBasicApi2025.Migrations
{
    /// <inheritdoc />
    public partial class AddSpotifyAccountActivity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // MySQL commits DDL independently of the EF migration history insert.
            // Add only missing columns so a restart can resume a partial migration.
            migrationBuilder.Sql("""
                SET @spotify_activity_schema_sql = (
                    SELECT COALESCE(CONCAT('ALTER TABLE `SpUsers` ',
                        GROUP_CONCAT(CONCAT('ADD COLUMN `', expected_column.Name, '` ', expected_column.Definition)
                            ORDER BY expected_column.Name SEPARATOR ', ')), 'SELECT 1')
                    FROM (
                        SELECT 'LastAlbumsSyncAtUtc' AS Name, 'datetime(6) NULL' AS Definition
                        UNION ALL SELECT 'LastArtistsSyncAtUtc', 'datetime(6) NULL'
                        UNION ALL SELECT 'LastPlaylistsSyncAtUtc', 'datetime(6) NULL'
                        UNION ALL SELECT 'LastSpotifyLoginAtUtc', 'datetime(6) NULL'
                        UNION ALL SELECT 'LastTracksSyncAtUtc', 'datetime(6) NULL'
                        UNION ALL SELECT 'ProfileConfirmed', 'tinyint(1) NOT NULL DEFAULT 0'
                    ) AS expected_column
                    LEFT JOIN INFORMATION_SCHEMA.COLUMNS AS existing_column
                        ON existing_column.TABLE_SCHEMA = DATABASE() AND existing_column.TABLE_NAME = 'SpUsers'
                        AND existing_column.COLUMN_NAME = expected_column.Name
                    WHERE existing_column.COLUMN_NAME IS NULL
                );
                PREPARE spotify_activity_schema_statement FROM @spotify_activity_schema_sql;
                EXECUTE spotify_activity_schema_statement;
                DEALLOCATE PREPARE spotify_activity_schema_statement;
                """, suppressTransaction: true);

            // A foreign key must match the referenced column's character set and collation.
            migrationBuilder.Sql("""
                SET @spotify_activity_schema_sql = (
                    SELECT CONCAT(
                        'CREATE TABLE IF NOT EXISTS `SpotifyActivityDays` (',
                        '`UserId` varchar(255) NOT NULL, ',
                        '`DayUtc` date NOT NULL, ',
                        '`LastUsedAtUtc` datetime(6) NOT NULL, ',
                        'PRIMARY KEY (`UserId`, `DayUtc`), ',
                        'CONSTRAINT `FK_SpotifyActivityDays_SpUsers_UserId` FOREIGN KEY (`UserId`) ',
                        'REFERENCES `SpUsers` (`Id`) ON DELETE CASCADE',
                        ') ENGINE=InnoDB DEFAULT CHARACTER SET ', CHARACTER_SET_NAME, ' COLLATE ', COLLATION_NAME)
                    FROM INFORMATION_SCHEMA.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SpUsers' AND COLUMN_NAME = 'Id'
                );
                PREPARE spotify_activity_schema_statement FROM @spotify_activity_schema_sql;
                EXECUTE spotify_activity_schema_statement;
                DEALLOCATE PREPARE spotify_activity_schema_statement;
                """, suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SpotifyActivityDays");

            migrationBuilder.DropColumn(
                name: "LastAlbumsSyncAtUtc",
                table: "SpUsers");

            migrationBuilder.DropColumn(
                name: "LastArtistsSyncAtUtc",
                table: "SpUsers");

            migrationBuilder.DropColumn(
                name: "LastPlaylistsSyncAtUtc",
                table: "SpUsers");

            migrationBuilder.DropColumn(
                name: "LastSpotifyLoginAtUtc",
                table: "SpUsers");

            migrationBuilder.DropColumn(
                name: "LastTracksSyncAtUtc",
                table: "SpUsers");

            migrationBuilder.DropColumn(
                name: "ProfileConfirmed",
                table: "SpUsers");
        }
    }
}
