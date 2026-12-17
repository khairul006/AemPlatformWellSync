# ===============================
# BUILD STAGE
# ===============================
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

# copy csproj and restore (cache friendly)
COPY *.csproj ./
RUN dotnet restore -r linux-x64

# copy source and publish
COPY . ./
RUN dotnet publish AemPlatformWellSync.csproj -c Release -o /app/publish -r linux-x64 --self-contained false --no-restore /p:PublishTrimmed=false

# ===============================
# RUNTIME STAGE
# ===============================
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app

# Install missing lib for PostgreSQL/Npgsql Kerberos support
RUN apt-get update && \
    apt-get install -y --no-install-recommends \
        libkrb5-3 \
        krb5-locales \
        libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "AemPlatformWellSync.dll"]
