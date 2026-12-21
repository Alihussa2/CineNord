using System.Runtime.Serialization;
using CineNord.Soap.Contracts;

namespace CineNord.Soap.Faults;

// De tre faults, API'et kan returnere. De er erklaeret med [FaultContract] paa operationerne,
// saa klienten kan se i WSDL'en, hvilke fejl hver operation kan give.

[DataContract(Namespace = BookingNamespaces.Booking)]
public class BookingNotFoundFault
{
    [DataMember(Order = 1)] public int BookingId { get; set; }
    [DataMember(Order = 2)] public string Message { get; set; } = "";
}

[DataContract(Namespace = BookingNamespaces.Booking)]
public class SeatAlreadyBookedFault
{
    [DataMember(Order = 1)] public int ScreeningId { get; set; }
    [DataMember(Order = 2)] public int SeatId { get; set; }
    [DataMember(Order = 3)] public string Message { get; set; } = "";
}

[DataContract(Namespace = BookingNamespaces.Booking)]
public class InvalidInputFault
{
    [DataMember(Order = 1)] public string Field { get; set; } = "";
    [DataMember(Order = 2)] public string Message { get; set; } = "";
}
