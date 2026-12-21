using System.Data.Common;
using Grpc.Core;
using Grpc.Core.Interceptors;

namespace CineNord.Grpc.Services;

// Svarer UNAVAILABLE i stedet for UNKNOWN, hvis databasen ikke svarer
public class DatabaseErrorInterceptor(ILogger<DatabaseErrorInterceptor> logger) : Interceptor
{
    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        try { return await continuation(request, context); }
        catch (Exception ex) when (IsDatabaseError(ex)) { throw Unavailable(ex); }
    }

    public override async Task DuplexStreamingServerHandler<TRequest, TResponse>(
        IAsyncStreamReader<TRequest> requestStream, IServerStreamWriter<TResponse> responseStream,
        ServerCallContext context, DuplexStreamingServerMethod<TRequest, TResponse> continuation)
    {
        try { await continuation(requestStream, responseStream, context); }
        catch (Exception ex) when (IsDatabaseError(ex)) { throw Unavailable(ex); }
    }

    private static bool IsDatabaseError(Exception? ex) =>
        ex is not null && (ex is DbException || IsDatabaseError(ex.InnerException));

    private RpcException Unavailable(Exception ex)
    {
        logger.LogError(ex, "Databasefejl");
        return new RpcException(new Status(StatusCode.Unavailable, "Databasen svarer ikke, proev igen senere"));
    }
}
