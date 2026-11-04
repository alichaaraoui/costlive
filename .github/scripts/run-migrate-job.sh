#!/usr/bin/env bash
# Starts the Container Apps migrate job and waits for it (deploy.yml). Fails if the execution fails.
#   run-migrate-job.sh <resource-group> <job-name>
set -euo pipefail
rg="$1"
job="$2"

execution="$(az containerapp job start -g "$rg" -n "$job" --query name -o tsv)"
echo "Started $job execution $execution"
for _ in $(seq 1 60); do
  status="$(az containerapp job execution show -g "$rg" -n "$job" --job-execution-name "$execution" --query properties.status -o tsv)"
  case "$status" in
    Succeeded) echo "Migrations applied."; exit 0 ;;
    Failed|Stopped|Degraded)
      echo "::error::Migration job $execution ended with status $status. Logs: az containerapp job logs show -g $rg -n $job --execution $execution --container migrate"
      exit 1 ;;
  esac
  sleep 10
done
echo "::error::Migration job $execution did not finish within 10 minutes"
exit 1
