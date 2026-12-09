/* 19_seed_merge6.sql (2026-12-08) - settings for the GitHub cPanel code merged on 8 Dec 2026
   (member cPanel 6665db7 -> e1aaf8b: CheckLogin, ProcessAPIWithK, AppApi, IdActivationOnline, KYC pages).
   Each row keeps exactly what GitHub's code does for that company.
   Run on the MASTER (mlmmenumaster-test) AFTER 18_seed_merge5.sql. Safe to run again.
   A value that already exists (e.g. set in Super Admin) is never overwritten.
   The DELETEs remove only old SEED rows that GitHub's new code no longer has (never Super Admin choices). */
SET NOCOUNT ON;

-- CheckLogin: shopping-site Add BV with PV + activation - GitHub moved this branch from 1112 to 1111
IF NOT EXISTS (SELECT 1 FROM dbo.Cfg_Feature WHERE CompanyID = 1111 AND FeatureKey = 'checklogin.addbv_income_with_pv') INSERT dbo.Cfg_Feature (CompanyID, FeatureKey, FeatureValue, IsEnabled, UpdatedBy, UpdatedAt) VALUES (1111, 'checklogin.addbv_income_with_pv', N'1', 1, N'19_seed (GitHub merge 2026-12-08)', GETDATE());
DELETE FROM dbo.Cfg_Feature WHERE CompanyID = 1112 AND FeatureKey = 'checklogin.addbv_income_with_pv' AND UpdatedBy LIKE '%seed%';

-- App / older API joining (ProcessAPIWithK)
IF NOT EXISTS (SELECT 1 FROM dbo.Cfg_Feature WHERE CompanyID = 1111 AND FeatureKey = 'processapiwithk.join_password_from_request') INSERT dbo.Cfg_Feature (CompanyID, FeatureKey, FeatureValue, IsEnabled, UpdatedBy, UpdatedAt) VALUES (1111, 'processapiwithk.join_password_from_request', N'1', 1, N'19_seed (GitHub merge 2026-12-08)', GETDATE());
IF NOT EXISTS (SELECT 1 FROM dbo.Cfg_Feature WHERE CompanyID = 1111 AND FeatureKey = 'processapiwithk.join_company_regtype') INSERT dbo.Cfg_Feature (CompanyID, FeatureKey, FeatureValue, IsEnabled, UpdatedBy, UpdatedAt) VALUES (1111, 'processapiwithk.join_company_regtype', N'1', 1, N'19_seed (GitHub merge 2026-12-08)', GETDATE());
-- GitHub removed the 1112 "save country" joining branch (1112 now uses the common insert)
DELETE FROM dbo.Cfg_Feature WHERE CompanyID = 1112 AND FeatureKey = 'processapiwithk.join_save_country' AND UpdatedBy LIKE '%seed%';
-- App referral links for 1111 -> vevidawellness.com
IF NOT EXISTS (SELECT 1 FROM dbo.Cfg_Feature WHERE CompanyID = 1111 AND FeatureKey = 'processapiwithk.referral_site_url') INSERT dbo.Cfg_Feature (CompanyID, FeatureKey, FeatureValue, IsEnabled, UpdatedBy, UpdatedAt) VALUES (1111, 'processapiwithk.referral_site_url', N'https://vevidawellness.com', 1, N'19_seed (GitHub merge 2026-12-08)', GETDATE());
IF NOT EXISTS (SELECT 1 FROM dbo.Cfg_Feature WHERE CompanyID = 1111 AND FeatureKey = 'appapi.referral_link_vevidawellness') INSERT dbo.Cfg_Feature (CompanyID, FeatureKey, FeatureValue, IsEnabled, UpdatedBy, UpdatedAt) VALUES (1111, 'appapi.referral_link_vevidawellness', N'1', 1, N'19_seed (GitHub merge 2026-12-08)', GETDATE());

-- ADMIN panel (GitHub Basic-MLM-ADMIN 8d624b9 -> 4ea8c80)
-- Payment request approval: 40% promo credit to fixed uplines (sp_VevidaPromoCredit40), whole approval in one transaction
IF NOT EXISTS (SELECT 1 FROM dbo.Cfg_Feature WHERE CompanyID = 1111 AND FeatureKey = 'approvepaymentreqs.promo_credit40') INSERT dbo.Cfg_Feature (CompanyID, FeatureKey, FeatureValue, IsEnabled, UpdatedBy, UpdatedAt) VALUES (1111, 'approvepaymentreqs.promo_credit40', N'1', 1, N'19_seed (GitHub merge 2026-12-08)', GETDATE());
IF NOT EXISTS (SELECT 1 FROM dbo.Cfg_Feature WHERE CompanyID = 1111 AND FeatureKey = 'approvepaymentreqscompwise.promo_credit40') INSERT dbo.Cfg_Feature (CompanyID, FeatureKey, FeatureValue, IsEnabled, UpdatedBy, UpdatedAt) VALUES (1111, 'approvepaymentreqscompwise.promo_credit40', N'1', 1, N'19_seed (GitHub merge 2026-12-08)', GETDATE());
-- ID verification page: send the "verified" SMS
IF NOT EXISTS (SELECT 1 FROM dbo.Cfg_Feature WHERE CompanyID = 1041 AND FeatureKey = 'idverified.verify_sms') INSERT dbo.Cfg_Feature (CompanyID, FeatureKey, FeatureValue, IsEnabled, UpdatedBy, UpdatedAt) VALUES (1041, 'idverified.verify_sms', N'1', 1, N'19_seed (GitHub merge 2026-12-08)', GETDATE());

-- Sandbox KYC key / secret (kyc.sandbox_api_key, kyc.sandbox_api_secret): NOT seeded - enter them in Super Admin.

IF EXISTS (SELECT 1 FROM dbo.M_CompanyMasterNew WHERE ID = 1041) EXEC dbo.Cfg_Touch @CompanyID = 1041;
IF EXISTS (SELECT 1 FROM dbo.M_CompanyMasterNew WHERE ID = 1111) EXEC dbo.Cfg_Touch @CompanyID = 1111;
IF EXISTS (SELECT 1 FROM dbo.M_CompanyMasterNew WHERE ID = 1112) EXEC dbo.Cfg_Touch @CompanyID = 1112;
