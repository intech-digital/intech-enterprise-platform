FROM mcr.microsoft.com/dotnet/sdk:10.0.405-noble@sha256:8e275ae10c1e25bad09a33afd15ae38a96fb8c7b7183b3a158a35d58e4dd46da AS build
WORKDIR /source
COPY Directory.Build.props Directory.Packages.props global.json ./
COPY src/backend/ src/backend/
RUN dotnet restore src/backend/Intech.Api/Intech.Api.csproj --locked-mode && dotnet restore src/backend/Intech.Worker/Intech.Worker.csproj --locked-mode && dotnet restore src/backend/Intech.DataMigration/Intech.DataMigration.csproj --locked-mode
RUN dotnet publish src/backend/Intech.Api -c Release --no-restore -o /out/api /p:UseAppHost=false && dotnet publish src/backend/Intech.Worker -c Release --no-restore -o /out/worker /p:UseAppHost=false && dotnet publish src/backend/Intech.DataMigration -c Release --no-restore -o /out/maintenance /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-noble@sha256:70aed2775011f119f2f2cca25a498b252db7bd67e6a683fd2b76ac729c21e784 AS runtime
ARG VERSION=v0.1.0-rc.1
ARG REVISION=local
LABEL org.opencontainers.image.source="https://github.com/intech-digital/intech-enterprise-platform" org.opencontainers.image.version=$VERSION org.opencontainers.image.revision=$REVISION
WORKDIR /app
RUN mkdir -p /var/intech/keys/core /var/intech/keys/notifications && chown -R 1654:1654 /var/intech && chmod 700 /var/intech/keys/core /var/intech/keys/notifications
ENV DOTNET_ENVIRONMENT=Packaging ASPNETCORE_ENVIRONMENT=Packaging ASPNETCORE_URLS=http://+:8080 INTECH_CONFIG_FILE=/run/secrets/config.json
USER 1654:1654
STOPSIGNAL SIGTERM

FROM runtime AS api
COPY --from=build --chown=1654:1654 /out/api/ ./
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s CMD ["dotnet", "Intech.Api.dll", "--container-health"]
ENTRYPOINT ["dotnet", "Intech.Api.dll"]

FROM runtime AS worker
COPY --from=build --chown=1654:1654 /out/worker/ ./
ENV INTECH_HEARTBEAT_PATH=/tmp/intech-worker-heartbeat
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s CMD ["dotnet", "Intech.Worker.dll", "--container-health"]
ENTRYPOINT ["dotnet", "Intech.Worker.dll"]

FROM runtime AS maintenance
COPY --from=build --chown=1654:1654 /out/maintenance/ ./
COPY --chown=1654:1654 tests/fixtures/sales.synthetic.json /app/fixtures/sales.synthetic.json
ENTRYPOINT ["dotnet", "Intech.DataMigration.dll", "--packaging"]
CMD ["status"]
