#!/usr/bin/env bash
# Runs `dotnet CostLive.Api.dll --migrate` as a one-off ECS Fargate task with the given API image and waits for it
# (deploy.yml, before the api service moves to that image). Fails unless the container exits 0.
#   run-migrate-task.sh <api image uri>
# Needs the CostLivePilot stack outputs; reads them with the AWS CLI.
set -euo pipefail
image="$1"
stack="${STACK_NAME:-CostLivePilot}"

output() {
  aws cloudformation describe-stacks --stack-name "$stack" \
    --query "Stacks[0].Outputs[?OutputKey=='$1'].OutputValue" --output text
}
cluster="$(output ClusterName)"
family="$(output MigrateTaskFamily)"
subnets="$(output TaskSubnets)"
sg="$(output ApiSecurityGroupId)"
log_group="$(output MigrateLogGroup)"

# A new revision of the migrate family that differs from the latest only in its image. The next `cdk deploy`
# registers its own revision with the same image, so this one is just history.
definition="$(aws ecs describe-task-definition --task-definition "$family" --query taskDefinition --output json \
  | jq --arg image "$image" '
      .containerDefinitions[0].image = $image
      | {family, taskRoleArn, executionRoleArn, networkMode, containerDefinitions, requiresCompatibilities, cpu, memory, runtimePlatform}
      | with_entries(select(.value != null))')"
task_definition="$(aws ecs register-task-definition --cli-input-json "$definition" \
  --query taskDefinition.taskDefinitionArn --output text)"
echo "Registered $task_definition"

task="$(aws ecs run-task --cluster "$cluster" --launch-type FARGATE --task-definition "$task_definition" \
  --started-by deploy-migrate \
  --network-configuration "awsvpcConfiguration={subnets=[$subnets],securityGroups=[$sg],assignPublicIp=ENABLED}" \
  --query 'tasks[0].taskArn' --output text)"
if [ -z "$task" ] || [ "$task" = "None" ]; then
  echo "::error::run-task did not start the migrate task"
  exit 1
fi
echo "Started $task"

# tasks-stopped polls every 6 s for up to 10 minutes.
if ! aws ecs wait tasks-stopped --cluster "$cluster" --tasks "$task"; then
  echo "::error::Migrate task $task did not stop within 10 minutes"
  exit 1
fi

exit_code="$(aws ecs describe-tasks --cluster "$cluster" --tasks "$task" --query 'tasks[0].containers[0].exitCode' --output text)"
reason="$(aws ecs describe-tasks --cluster "$cluster" --tasks "$task" --query 'tasks[0].stoppedReason' --output text)"
task_id="${task##*/}"
echo "--- migrate log ($log_group, stream migrate/migrate/$task_id)"
aws logs get-log-events --log-group-name "$log_group" --log-stream-name "migrate/migrate/$task_id" \
  --start-from-head --query 'events[].message' --output text 2>/dev/null | tr '\t' '\n' | tail -n 50 || true

if [ "$exit_code" != "0" ]; then
  echo "::error::Migrations failed (exit code $exit_code, $reason). Nothing was deployed; the API still runs the previous image."
  exit 1
fi
echo "Migrations applied."
