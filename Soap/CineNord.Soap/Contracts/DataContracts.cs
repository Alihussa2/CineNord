using System.Runtime.Serialization;

namespace CineNord.Soap.Contracts;

// Sammensatte typer, der sendes i SOAP-beskederne.
// [DataContract] goer, at SoapCore beskriver dem som XSD-typer i WSDL'ens <types>-sektion.

[DataContract(Namespace = BookingNamespaces.Booking)]
public class BookingDto
{
    [DataMember(Order = 1)] public int BookingId { get; set; }
    [DataMember(Order = 2)] public int ScreeningId { get; set; }
    [DataMember(Order = 3)] public string MovieTitle { get; set; } = "";
    [DataMember(Order = 4)] public string CinemaName { get; set; } = "";
    [DataMember(Order = 5)] public DateTime StartsAt { get; set; }
    [DataMember(Order = 6)] public int SeatId { get; set; }
    [DataMember(Order = 7)] public string Seat { get; set; } = "";
    [DataMember(Order = 8)] public string CustomerEmail { get; set; } = "";
    [DataMember(Order = 9)] public string Status { get; set; } = "";
    [DataMember(Order = 10)] public DateTime CreatedAt { get; set; }
}

[DataContract(Namespace = BookingNamespaces.Booking)]
public class SeatDto
{
    [DataMember(Order = 1)] public int SeatId { get; set; }
    [DataMember(Order = 2)] public string RowLetter { get; set; } = "";
    [DataMember(Order = 3)] public int SeatNumber { get; set; }
}

public static class BookingNamespaces
{
    public const string Booking = "http://cinenord.dk/booking";
}
