namespace BCOBCA.BLL.Common;

public static class ShippingOutcomeRules
{
    public static bool Interim(string cause)=>cause is "UNDETERMINED" or "CARRIER_INCIDENT";
    public static bool CaseCause(string cause)=>cause is "SUCCESS" or "SHOP_FAULT" or "PLATFORM_FAULT" or "CUSTOMER_CHANGE_AFTER_DELIVERY" or "UNDETERMINED" or "CARRIER_INCIDENT"
        or "CUSTOMER_REFUSAL" or "CUSTOMER_UNREACHABLE" or "CUSTOMER_CHANGE_IN_TRANSIT";
    // Do not infer shop/carrier fault from a recipient's damaged/wrong-item claim.
    public static string GhnCause(string? code)=>code switch{
        "GHN-DFC1A2" or "GHN-DFC1A4"=>"CUSTOMER_UNREACHABLE",
        "GHN-DCD0A8"=>"CUSTOMER_CHANGE_IN_TRANSIT",
        "GHN-DCD1A5" or "GHN-DFC1A7"=>"CUSTOMER_REFUSAL",
        _=>"UNDETERMINED"};
}
