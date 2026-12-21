using System.ServiceModel;
using CineNord.Soap.Faults;

namespace CineNord.Soap.Contracts;

// Kontrakten for SOAP-API'et. SoapCore laver WSDL'en ud fra dette interface:
//   [ServiceContract]  -> <wsdl:portType> + <wsdl:binding> + <wsdl:service>
//   [OperationContract] -> en <wsdl:operation> med input- og output-<wsdl:message>
//   [FaultContract]     -> et <wsdl:fault>-element paa operationen
[ServiceContract(Namespace = BookingNamespaces.Booking)]
public interface IBookingService
{
    // ---- Laeser data ----

    [OperationContract]
    [FaultContract(typeof(BookingNotFoundFault))]
    [FaultContract(typeof(InvalidInputFault))]
    Task<BookingDto> GetBooking(int bookingId);

    [OperationContract]
    [FaultContract(typeof(InvalidInputFault))]
    Task<List<SeatDto>> GetAvailableSeats(int screeningId);

    // ---- AEndrer data ----

    [OperationContract]
    [FaultContract(typeof(SeatAlreadyBookedFault))]
    [FaultContract(typeof(InvalidInputFault))]
    Task<BookingDto> CreateBooking(int screeningId, int seatId, string customerEmail);

    [OperationContract]
    [FaultContract(typeof(BookingNotFoundFault))]
    [FaultContract(typeof(InvalidInputFault))]
    Task<BookingDto> CancelBooking(int bookingId);
}
