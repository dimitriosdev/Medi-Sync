output "telemetry_table_name" {
  description = "Name of the telemetry-records DynamoDB table"
  value       = aws_dynamodb_table.telemetry_records.name
}

output "telemetry_table_arn" {
  description = "ARN of the telemetry-records DynamoDB table"
  value       = aws_dynamodb_table.telemetry_records.arn
}

output "failed_packets_table_name" {
  description = "Name of the failed-packets DynamoDB table"
  value       = aws_dynamodb_table.failed_packets.name
}

output "failed_packets_table_arn" {
  description = "ARN of the failed-packets DynamoDB table"
  value       = aws_dynamodb_table.failed_packets.arn
}

output "aws_region" {
  description = "AWS region where tables are deployed"
  value       = var.aws_region
}

output "billing_mode" {
  description = "Active billing mode for both tables"
  value       = var.billing_mode
}

output "iam_policy_arn" {
  description = "ARN of the MediSync IAM policy — attach to your IAM user or role"
  value       = aws_iam_policy.medisync_dynamo_policy.arn
}
