using BCOBCA.BLL.Common;
using Xunit;
namespace BCOBCA.Tests;

public sealed class ReferralManagementRulesTests
{
    [Fact] public void SensitiveEvidenceRequiresSuperAdmin() { Assert.True(ReferralManagementRules.CanReadEvidence("SuperAdmin")); Assert.False(ReferralManagementRules.CanReadEvidence("Admin")); Assert.False(ReferralManagementRules.CanReadEvidence("Customer")); }
    [Fact] public void ChangeWithoutBaselineIsUnknown() { Assert.Null(ReferralManagementRules.Change(10, 0)); Assert.Equal(50m, ReferralManagementRules.Change(15, 10)); }
    [Fact] public void MetadataRejectsOversizeAndControls() { Assert.Null(ReferralManagementRules.Metadata("  ", 10)); Assert.Equal("device", ReferralManagementRules.Metadata(" device ", 10)); Assert.Throws<BusinessException>(() => ReferralManagementRules.Metadata("123456", 5)); Assert.Throws<BusinessException>(() => ReferralManagementRules.Metadata("a\nb", 10)); }
}
