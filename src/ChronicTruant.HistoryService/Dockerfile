# Сборка из корня репозитория: docker build -f src/ChronicTruant.HistoryService/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo

# Сначала только файлы проектов — восстановление пакетов кэшируется, пока они не меняются.
COPY Directory.Build.props ./
COPY src/ChronicTruant.Core/ChronicTruant.Core.csproj src/ChronicTruant.Core/
COPY src/ChronicTruant.LessonQueue/ChronicTruant.LessonQueue.csproj src/ChronicTruant.LessonQueue/
COPY src/ChronicTruant.HistoryService/ChronicTruant.HistoryService.csproj src/ChronicTruant.HistoryService/
RUN dotnet restore src/ChronicTruant.HistoryService/ChronicTruant.HistoryService.csproj

COPY src/ChronicTruant.Core/ src/ChronicTruant.Core/
COPY src/ChronicTruant.LessonQueue/ src/ChronicTruant.LessonQueue/
COPY src/ChronicTruant.HistoryService/ src/ChronicTruant.HistoryService/
RUN dotnet publish src/ChronicTruant.HistoryService/ChronicTruant.HistoryService.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
ENTRYPOINT ["dotnet", "ChronicTruant.HistoryService.dll"]
