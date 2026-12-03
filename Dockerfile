FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/EShop.Api/EShop.Api.csproj -c Release -o /app --no-self-contained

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