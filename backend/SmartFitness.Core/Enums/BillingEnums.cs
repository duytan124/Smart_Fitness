namespace SmartFitness.Core.Enums;

public enum SubscriptionKind
{
    Hv,
    Pt
}

public enum DiscountType
{
    Percent,
    FixedAmount
}

public enum SubscriptionRecordStatus
{
    Active,
    Frozen,
    Expired,
    Depleted
}

public enum PaymentMethod
{
    VnPay,
    Cash
}

public enum InvoiceStatus
{
    Pending,
    Paid,
    Failed,
    Expired
}

public enum FreezeStatus
{
    Active,
    Completed,
    Cancelled
}
