FROM mcr.microsoft.com/dotnet/sdk:10.0.405-noble@sha256:8e275ae10c1e25bad09a33afd15ae38a96fb8c7b7183b3a158a35d58e4dd46da AS build
WORKDIR /source
COPY Directory.Build.props Directory.Packages.props global.json ./
COPY src/backend/ src/backend/
RUN dotnet restore src/backend/Intech.Api/Intech.Api.csproj --locked-mode && dotnet restore src/backend/Intech.Worker/Intech.Worker.csproj --locked-mode && dotnet restore src/backend/Intech.DataMigration/Intech.DataMigration.csproj --locked-mode
RUN dotnet publish src/backend/Intech.Api -c Release --no-restore -o /out/api /p:UseAppHost=false && dotnet publish src/backend/Intech.Worker -c Release --no-restore -o /out/worker /p:UseAppHost=false && dotnet publish src/backend/Intech.DataMigration -c Release --no-restore -o /out/maintenance /p:UseAppHost=false
RUN mkdir -p /keys/core /keys/notifications && chmod 700 /keys/core /keys/notifications

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-noble-chiseled-extra@sha256:d423e62cc92855b5bfcd0ddde7d03d11731d5e689ec82f7e93a1756302a400a8 AS runtime
ARG VERSION=v0.1.0-rc.1
ARG REVISION=local
LABEL org.opencontainers.image.source="https://github.com/intech-digital/intech-enterprise-platform" org.opencontainers.image.version=$VERSION org.opencontainers.image.revision=$REVISION
WORKDIR /app
COPY --from=build --chown=1654:1654 /keys/ /var/intech/keys/
ENV DOTNET_ENVIRONMENT=Packaging ASPNETCORE_ENVIRONMENT=Packaging ASPNETCORE_URLS=http://+:8080 INTECH_CONFIG_FILE=/run/secrets/config.json
USER 1654:1654
STOPSIGNAL SIGTERM

FROM runtime AS api
COPY --from=build --chown=1654:1654 /out/api/ ./
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s CMD ["dotnet", "Intech.Api.dll", "--container-health"]
ENTRYPOINT ["dotnet", "Intech.Api.dll"]

# pg_dump and pg_restore must match the PostgreSQL major version of the server.
FROM postgres:17.12-bookworm@sha256:b05ed042e6779f57c6a9b67eb475035c254a7ac8b6dfb1280491aa5bd83da3b8 AS postgres-client
RUN mkdir -p /client/bin /client/client-lib /client-data && cp /usr/lib/postgresql/17/bin/pg_dump /usr/lib/postgresql/17/bin/pg_restore /client/bin/ \
    && ldd /client/bin/pg_dump /client/bin/pg_restore | awk '$2 == "=>" { print $3 }' | sort -u | grep -vE '/(libc|libm|libresolv)\.so' | xargs -I{} cp -L {} /client/client-lib/

FROM runtime AS worker
COPY --from=build --chown=1654:1654 /out/worker/ ./
COPY --from=postgres-client /client/ /opt/postgresql/
COPY --from=postgres-client --chown=1654:1654 /client-data/ /var/intech/backups/
ENV INTECH_HEARTBEAT_PATH=/tmp/intech-worker-heartbeat
ENV Backup__PgBin=/opt/postgresql/bin
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s CMD ["dotnet", "Intech.Worker.dll", "--container-health"]
ENTRYPOINT ["dotnet", "Intech.Worker.dll"]

FROM runtime AS maintenance
COPY --from=build --chown=1654:1654 /out/maintenance/ ./
COPY --chown=1654:1654 tests/fixtures/sales.synthetic.json /app/fixtures/sales.synthetic.json
ENTRYPOINT ["dotnet", "Intech.DataMigration.dll", "--packaging"]
CMD ["status"]
