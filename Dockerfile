# Build the ASP.NET Core signaling service with the same SDK as CI
FROM mcr.microsoft.com/dotnet/sdk:10.0.100 AS build
WORKDIR /source

COPY src/EmirRemote.Server/EmirRemote.Server.csproj src/EmirRemote.Server/
RUN dotnet restore src/EmirRemote.Server/EmirRemote.Server.csproj

COPY . .
RUN dotnet publish src/EmirRemote.Server/EmirRemote.Server.csproj \
    --configuration Release \
    --output /app/publish \
    /p:UseAppHost=false

# Small runtime image
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=10000
EXPOSE 10000
ENTRYPOINT ["dotnet", "EmirRemote.Server.dll"]
