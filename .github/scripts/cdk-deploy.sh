#!/usr/bin/env bash
# Runs `cdk deploy CostLivePilot` from infra/ with context taken from the environment (deploy.yml sets it from
# repository variables). Extra `-c key=value` arguments are passed through, e.g. the image tags or firstDeploy=true.
#   cdk-deploy.sh -c apiImageTag=<sha> -c webImageTag=<sha>
set -euo pipefail
cd "$(dirname "$0")/../../infra"

ctx=()
add() { # add <context key> <value>: only non-empty values, so cdk.json keeps its defaults otherwise
  if [ -n "${2:-}" ]; then ctx+=(-c "$1=$2"); fi
}
add authAuthority "${AUTH_AUTHORITY:-}"
add authClientId "${AUTH_CLIENT_ID:-}"
add authAudience "${AUTH_AUDIENCE:-}"
add authJwksUri "${AUTH_JWKS_URI:-}"
add authIssuer "${AUTH_ISSUER:-}"
add domainName "${DOMAIN_NAME:-}"
add hostedZoneId "${HOSTED_ZONE_ID:-}"
add hostedZoneName "${HOSTED_ZONE_NAME:-}"
add certificateArn "${CERTIFICATE_ARN:-}"
add enableRedis "${ENABLE_REDIS:-}"
add apiDesiredCount "${API_DESIRED_COUNT:-}"
add dbHostOverride "${DB_HOST_OVERRIDE:-}"
add otlpEndpoint "${OTLP_ENDPOINT:-}"
add otlpProtocol "${OTLP_PROTOCOL:-}"

npx cdk deploy CostLivePilot \
  --require-approval never \
  --no-notices \
  --progress events \
  --outputs-file cdk-outputs.json \
  "${ctx[@]}" "$@"
