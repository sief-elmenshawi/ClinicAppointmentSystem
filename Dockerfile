FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Clinic.APISolution.slnx", "./"]
COPY ["Clinic.API/Clinic.API.csproj", "Clinic.API/"]
COPY ["Clinic.Application/Clinic.Application.csproj", "Clinic.Application/"]
COPY ["Clinic.Domain/Clinic.Domain.csproj", "Clinic.Domain/"]
COPY ["Clinic.Infrastructure/Clinic.Infrastructure.csproj", "Clinic.Infrastructure/"]
COPY ["Clinic.Tests/Clinic.Tests.csproj", "Clinic.Tests/"]
RUN dotnet restore "Clinic.APISolution.slnx"

COPY . .
RUN dotnet publish "Clinic.API/Clinic.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
COPY --from=build /app/publish .
ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet Clinic.API.dll"]
