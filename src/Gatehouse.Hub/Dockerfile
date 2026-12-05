# The hub worker. Built from the repository root:
#   az acr build -r gatehouseacr -t gatehouse-hub:<tag> --build-arg COMMIT=<commit> -f src/Gatehouse.Hub/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Gatehouse.Core/Gatehouse.Core.csproj src/Gatehouse.Core/
COPY src/Gatehouse.Standards/Gatehouse.Standards.csproj src/Gatehouse.Standards/
COPY src/Gatehouse.Hub/Gatehouse.Hub.csproj src/Gatehouse.Hub/
RUN dotnet restore src/Gatehouse.Hub/Gatehouse.Hub.csproj
COPY src/Gatehouse.Core/ src/Gatehouse.Core/
COPY src/Gatehouse.Standards/ src/Gatehouse.Standards/
COPY src/Gatehouse.Hub/ src/Gatehouse.Hub/
COPY prompts/ prompts/
# The register entries, for evaluation runs that name one. The project file copies the entries
# only; the expected answers stay in this build stage and never reach the image.
COPY register/ register/
# The measures of the organization: the thresholds an assessment holds the results of a system against.
COPY measures/ measures/
# What the hub and the scripts of the intake both read. The project file copies the schema of
# a draft, the checklist and the sources of the test set only; the cases that hold the checks
# and the expected rows of the test set stay in this build stage and never reach the image.
COPY registration/ registration/
RUN dotnet publish src/Gatehouse.Hub/Gatehouse.Hub.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app .
# The commit of main this image was built from. The deploy hands it to the build, and every run
# record the hub makes names it. A build by hand that gives none says "unknown", which the hub
# does not keep.
ARG COMMIT=unknown
ENV GATEHOUSE_COMMIT=$COMMIT
USER app
ENTRYPOINT ["dotnet", "Gatehouse.Hub.dll"]
