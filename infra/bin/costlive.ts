#!/usr/bin/env node
// CDK app entry: `npm run synth` (offline, no AWS account) or `npx cdk deploy CostLivePilot` (docs/deploy-aws.md).
import * as cdk from 'aws-cdk-lib';
import { readConfig } from '../lib/config.js';
import { CostLiveStack } from '../lib/costlive-stack.js';

const app = new cdk.App();

// Environment-agnostic on purpose: synth needs no credentials or lookups. The account and region come from the
// credentials `cdk deploy` runs with (AWS_REGION in deploy.yml).
new CostLiveStack(app, 'CostLivePilot', {
  config: readConfig(app.node),
  description: 'CostLive pilot: ECS Fargate (api + web), ALB, RDS PostgreSQL 17, optional ElastiCache Redis',
});
