FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /Server

COPY ["ExamPlannerServer/ExamPlannerServer.csproj", "ExamPlannerServer/"]
COPY ["DatabaseConnection/DatabaseConnection.csproj", "DatabaseConnection/"]

RUN dotnet restore "ExamPlannerServer/ExamPlannerServer.csproj"

COPY . .
WORKDIR /Server/ExamPlannerServer
RUN dotnet publish "ExamPlannerServer.csproj" -c Release -o /app/publish /p:UseAppHost=false





FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends libkrb5-3 libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

ENTRYPOINT [ "dotnet","ExamPlannerServer.dll" ]