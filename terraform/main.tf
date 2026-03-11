terraform {
  required_version = ">= 1.5.0"

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 5.0"
    }
  }

  # Local state — no S3 backend needed for development.
  # Add a backend "s3" block here if you move to team/shared workflows.
}

provider "aws" {
  region = var.aws_region
}

# ──────────────────────────────────────────────────────────────────────────────
# DynamoDB Table: telemetry-records
#
# Stores successfully synced SyncRecord entries.
# Partition key: RecordId (GUID string)
#
# COST: PROVISIONED at 5 RCU / 5 WCU.
#       AWS Free Tier = 25 RCU / 25 WCU permanently free.
#       This table costs $0.
# ──────────────────────────────────────────────────────────────────────────────
resource "aws_dynamodb_table" "telemetry_records" {
  name         = var.telemetry_table_name
  billing_mode = var.billing_mode
  hash_key     = "RecordId"

  # Ignored by AWS when billing_mode = PAY_PER_REQUEST
  read_capacity  = var.billing_mode == "PROVISIONED" ? var.read_capacity : null
  write_capacity = var.billing_mode == "PROVISIONED" ? var.write_capacity : null

  attribute {
    name = "RecordId"
    type = "S"
  }

  tags = {
    Project     = "MediSync"
    Environment = var.environment
    ManagedBy   = "Terraform"
  }
}

# ──────────────────────────────────────────────────────────────────────────────
# DynamoDB Table: failed-packets
#
# Dead letter store for records that could not be synced to the EHR
# after all Polly retry attempts and circuit-breaker fallback.
# Partition key: RecordId (GUID string)
#
# COST: Same as above — $0 within free tier.
# ──────────────────────────────────────────────────────────────────────────────
resource "aws_dynamodb_table" "failed_packets" {
  name         = var.failed_packets_table_name
  billing_mode = var.billing_mode
  hash_key     = "RecordId"

  read_capacity  = var.billing_mode == "PROVISIONED" ? var.read_capacity : null
  write_capacity = var.billing_mode == "PROVISIONED" ? var.write_capacity : null

  attribute {
    name = "RecordId"
    type = "S"
  }

  tags = {
    Project     = "MediSync"
    Environment = var.environment
    ManagedBy   = "Terraform"
    Purpose     = "DeadLetterQueue"
  }
}

# ──────────────────────────────────────────────────────────────────────────────
# IAM Policy: least-privilege DynamoDB access for the MediSync application.
# Grants only PutItem on both tables. Attach this to your IAM user or role.
# COST: IAM policies are free.
# ──────────────────────────────────────────────────────────────────────────────
resource "aws_iam_policy" "medisync_dynamo_policy" {
  name        = "MediSyncDynamoPolicy"
  description = "Least-privilege PutItem access to MediSync DynamoDB tables"

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid    = "AllowPutItem"
        Effect = "Allow"
        Action = ["dynamodb:PutItem"]
        Resource = [
          aws_dynamodb_table.telemetry_records.arn,
          aws_dynamodb_table.failed_packets.arn
        ]
      }
    ]
  })
}
