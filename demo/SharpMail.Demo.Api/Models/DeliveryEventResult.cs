using SharpMail.Data.Models;

namespace SharpMail.Demo.Api.Models;

public sealed record DeliveryEventResult(
    DeliveryRecordResult Result)
{
    public bool Appended => Result == DeliveryRecordResult.Recorded;
}
