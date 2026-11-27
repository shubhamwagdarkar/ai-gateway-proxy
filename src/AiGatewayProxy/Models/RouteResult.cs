namespace AiGatewayProxy.Models;

public record RouteResult(
    string Provider,
    string Model,
    bool Success,
    string? ErrorMessage = null
);
