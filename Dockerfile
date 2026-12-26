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

FROM ghcr.io/coflnet/aspnet:10.0-noble@sha256:0215c12aa94887b0495fbea515dbbff208916c2328cf7c351c1e35fe3e21365f
COPY --from=build --chown=$APP_UID:$APP_UID /app .

ENTRYPOINT ["dotnet", "SkySubscriptions.dll", "--hostBuilder:reloadConfigOnChange=false"]

VOLUME /data