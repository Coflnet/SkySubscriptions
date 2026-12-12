FROM mcr.microsoft.com/dotnet/sdk:10.0 as build
WORKDIR /build
ARG CACHEBUST=2
RUN git init dev && git -C dev remote add origin https://github.com/Coflnet/HypixelSkyblock.git && git -C dev fetch --depth=1 origin 259bf8354fc8c9007264433a1214bacba8df9516 && git -C dev checkout --detach FETCH_HEAD \
    && git init websocket-sharp && git -C websocket-sharp remote add origin https://github.com/Ekwav/websocket-sharp.git && git -C websocket-sharp fetch --depth=1 origin 63bc2b6303561a825dcfe6dbdecbf8dfa5e25203 && git -C websocket-sharp checkout --detach FETCH_HEAD \
    && git clone --depth=1 https://github.com/Coflnet/SkyFilter.git \
    && git clone --depth=1 https://github.com/Coflnet/SkyBackendForFrontend.git
# SkyFilter also ships a deps manifest and needs the same patched runtime dependencies.
COPY SkyFilter.props /build/SkyFilter/Directory.Build.props
WORKDIR /build/sky
COPY SkySubscriptions.csproj SkySubscriptions.csproj
RUN dotnet restore
COPY . .
RUN dotnet test
RUN dotnet publish -c release -o /app /p:UseAppHost=false /p:PublishReadyToRun=true

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble
RUN apt-get update \
    && apt-get install -y --only-upgrade --no-install-recommends apt libapt-pkg6.0t64 libc6 libc-bin \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app

COPY --from=build --chown=$APP_UID:$APP_UID /app .

ENV ASPNETCORE_URLS=http://+:8000 \
    DOTNET_EnableDiagnostics=0 \
    COMPlus_EnableDiagnostics=0 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    HOME=/tmp \
    TMPDIR=/tmp

USER $APP_UID

ENTRYPOINT ["dotnet", "SkySubscriptions.dll", "--hostBuilder:reloadConfigOnChange=false"]

VOLUME /data