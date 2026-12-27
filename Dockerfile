# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

# The build rules go first: the analyzers and the complexity limit apply inside the image too.
COPY global.json Directory.Build.props Directory.Packages.props CodeMetricsConfig.txt .editorconfig ./
COPY src/ChatArchiverBot.Domain/ChatArchiverBot.Domain.csproj src/ChatArchiverBot.Domain/
COPY src/ChatArchiverBot.Application/ChatArchiverBot.Application.csproj src/ChatArchiverBot.Application/
COPY src/ChatArchiverBot.Infrastructure/ChatArchiverBot.Infrastructure.csproj src/ChatArchiverBot.Infrastructure/
COPY src/ChatArchiverBot.Host/ChatArchiverBot.Host.csproj src/ChatArchiverBot.Host/
RUN dotnet restore src/ChatArchiverBot.Host/ChatArchiverBot.Host.csproj

COPY src/ src/
RUN dotnet publish src/ChatArchiverBot.Host/ChatArchiverBot.Host.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/runtime:10.0
# The month boundary is midnight in Kyiv: the zone data must be in the image.
RUN apt-get update \
    && export DEBIAN_FRONTEND=noninteractive \
    && apt-get install --yes --no-install-recommends tzdata libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
ENV TZ=Europe/Kyiv
WORKDIR /app
COPY --from=build /app ./
USER app
ENTRYPOINT ["dotnet", "ChatArchiverBot.Host.dll"]
