using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostLive.Api.Data.Migrations
{
    /// <summary>
    /// Hand-written part of <c>AccountsAndSharing</c> (M11): memberships for existing users, the Demo Firm architect,
    /// the non-owner app role and row-level security (spec 03 §5). Runs as the migration (owner) role.
    /// </summary>
    public partial class AccountsAndSharing
    {
        public const string AppRole = "costlive_app";

        /// <summary>Tables whose rows carry <c>organization_id</c> directly.</summary>
        internal static readonly string[] OrgTables =
        [
            "projects", "mapping_rules", "rate_imports", "audit_log", "organization_members", "invites",
            "device_tokens", "share_links", "project_comments", "rate_proposals",
        ];

        /// <summary>Tables that reach the organization through <c>project_id</c>.</summary>
        internal static readonly string[] ProjectTables =
        [
            "markups", "models", "change_events", "estimate_snapshots", "estimate_milestones", "project_rate_overrides",
        ];

        /// <summary>Library tables: shared (SAMPLE) rows are readable by everyone, writable by nobody but the owner role.</summary>
        internal static readonly string[] LibraryChildTables = ["cost_library_versions", "cost_items"];

        private static void UpData(MigrationBuilder b)
        {
            // Every existing user keeps their organization as a membership; "member" was the pre-M11 name for architect.
            b.Sql("""
                INSERT INTO organization_members (organization_id, user_id, role, created_at)
                SELECT organization_id, id,
                       CASE role WHEN 'owner' THEN 'owner' WHEN 'viewer' THEN 'viewer' ELSE 'architect' END,
                       created_at
                FROM users WHERE organization_id IS NOT NULL
                ON CONFLICT DO NOTHING;

                INSERT INTO users (id, organization_id, email, display_name, role, created_at)
                SELECT '00000000-0000-0000-0000-00000000a002', NULL, 'architect@costlive.local', 'Avery Architect', NULL, now()
                WHERE EXISTS (SELECT 1 FROM organizations WHERE id = '00000000-0000-0000-0000-00000000d001')
                  AND NOT EXISTS (SELECT 1 FROM users WHERE id = '00000000-0000-0000-0000-00000000a002' OR lower(email) = 'architect@costlive.local');

                INSERT INTO organization_members (organization_id, user_id, role, created_at)
                SELECT '00000000-0000-0000-0000-00000000d001', '00000000-0000-0000-0000-00000000a002', 'architect', now()
                WHERE EXISTS (SELECT 1 FROM users WHERE id = '00000000-0000-0000-0000-00000000a002')
                ON CONFLICT DO NOTHING;
                """);
        }

        private static void UpSecurity(MigrationBuilder b)
        {
            // The role is cluster-wide (several databases may share it); privileges and policies are per database.
            b.Sql($$"""
                DO $$ BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '{{AppRole}}') THEN
                        CREATE ROLE {{AppRole}} NOLOGIN;
                    END IF;
                END $$;
                DO $$ BEGIN
                    EXECUTE format('GRANT {{AppRole}} TO %I', current_user);
                EXCEPTION WHEN others THEN
                    RAISE NOTICE 'GRANT {{AppRole}} TO %: %', current_user, SQLERRM;
                END $$;

                GRANT USAGE ON SCHEMA public TO {{AppRole}};
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {{AppRole}};
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO {{AppRole}};
                REVOKE ALL ON TABLE "__EFMigrationsHistory" FROM {{AppRole}};
                ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {{AppRole}};
                ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO {{AppRole}};

                CREATE OR REPLACE FUNCTION app_current_org() RETURNS uuid
                    LANGUAGE sql STABLE
                    AS $$ SELECT NULLIF(current_setting('app.organization_id', true), '')::uuid $$;
                GRANT EXECUTE ON FUNCTION app_current_org() TO {{AppRole}};
                """);

            foreach (var t in OrgTables)
                Policy(b, t, "organization_id = app_current_org()");
            foreach (var t in ProjectTables)
                Policy(b, t, "project_id IN (SELECT id FROM projects)");

            Policy(b, "organizations", "id = app_current_org()");
            Policy(b, "cost_libraries", "organization_id = app_current_org()", read: "organization_id IS NULL OR organization_id = app_current_org()");
            foreach (var t in LibraryChildTables)
                Policy(b, t, "cost_library_id IN (SELECT id FROM cost_libraries WHERE organization_id = app_current_org())",
                    read: "cost_library_id IN (SELECT id FROM cost_libraries)");
            // Users are created and changed only through the system (owner) connection; tenants see their colleagues.
            b.Sql("""
                ALTER TABLE users ENABLE ROW LEVEL SECURITY;
                CREATE POLICY tenant_read ON users FOR SELECT USING (id IN (SELECT user_id FROM organization_members));
                """);
            // elements: no RLS. COPY FROM (snapshot writes) is not allowed on RLS tables; elements are only reached
            // through a model/project the tenant can already see (spec 03 §5).
        }

        private static void Policy(MigrationBuilder b, string table, string write, string read = null)
        {
            b.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
            b.Sql($"CREATE POLICY tenant ON {table} FOR ALL USING ({write}) WITH CHECK ({write});");
            if (read is not null) b.Sql($"CREATE POLICY tenant_read ON {table} FOR SELECT USING ({read});");
        }

        private static void DownSecurity(MigrationBuilder b)
        {
            foreach (var t in OrgTables.Concat(ProjectTables).Concat(LibraryChildTables).Append("organizations").Append("cost_libraries").Append("users"))
            {
                b.Sql($"DROP POLICY IF EXISTS tenant ON {t};");
                b.Sql($"DROP POLICY IF EXISTS tenant_read ON {t};");
                b.Sql($"ALTER TABLE {t} DISABLE ROW LEVEL SECURITY;");
            }
            b.Sql($$"""
                ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE SELECT, INSERT, UPDATE, DELETE ON TABLES FROM {{AppRole}};
                ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE USAGE, SELECT ON SEQUENCES FROM {{AppRole}};
                REVOKE ALL ON ALL TABLES IN SCHEMA public FROM {{AppRole}};
                REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM {{AppRole}};
                REVOKE USAGE ON SCHEMA public FROM {{AppRole}};
                DROP FUNCTION IF EXISTS app_current_org();
                """);
        }
    }
}
