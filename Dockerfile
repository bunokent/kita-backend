# syntax=docker/dockerfile:1

# ---- build stage: compile and publish with the SDK ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first so this layer is cached while the .csproj is unchanged.
COPY KitaBackend/KitaBackend.csproj KitaBackend/
RUN dotnet restore KitaBackend/KitaBackend.csproj

# Copy the rest and publish the API.
COPY . .
RUN dotnet publish KitaBackend/KitaBackend.csproj -c Release -o /app/publish /p:UseAppHost=false

# ---- runtime stage: smaller image with only the ASP.NET runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# Render injects PORT (default 10000) and routes public traffic to 0.0.0.0 on that port.
# ASPNETCORE_HTTP_PORTS makes Kestrel bind 0.0.0.0:10000, matching Render's expectation.
ENV ASPNETCORE_HTTP_PORTS=10000
EXPOSE 10000

ENTRYPOINT ["dotnet", "KitaBackend.dll"]