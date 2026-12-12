FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/EShop.Api/EShop.Api.csproj -c Release -o /app --no-self-contained
RUN dotnet tool restore \
    && ConnectionStrings__Default="Host=localhost;Database=eshop;Username=eshop;Password=build-only" \
       dotnet ef migrations bundle \
        --project src/EShop.Infrastructure \
        --startup-project src/EShop.Api \
        --configuration Release \
        --self-contained -r linux-x64 \
        --output /bundle/efbundle \
        --force

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0 AS migrate
WORKDIR /migrate
COPY --from=build /bundle/efbundle .
USER app
ENTRYPOINT ["./efbundle"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
RUN mkdir -p /data/images && chown -R app:app /data
USER app
ENV ASPNETCORE_ENVIRONMENT=Production \
    ImageStorage__RootPath=/data/images
EXPOSE 8080
ENTRYPOINT ["dotnet", "EShop.Api.dll"]