FROM mcr.microsoft.com/dotnet/sdk:10.0-noble@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 as build
WORKDIR /build
ARG CACHEBUST=2
RUN git init dev && git -C dev remote add origin https://github.com/Coflnet/HypixelSkyblock.git && git -C dev fetch --depth=1 origin ec399e2aabd84f695ee52536580658ea1106d7c5 && git -C dev checkout --detach FETCH_HEAD \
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

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb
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