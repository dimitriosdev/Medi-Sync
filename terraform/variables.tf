variable "aws_region" {
  description = "AWS region where resources are deployed"
  type        = string
  default     = "eu-central-1"
}

variable "billing_mode" {
  description = <<-EOT
    DynamoDB billing mode.
    - "PROVISIONED": use read_capacity/write_capacity (stays within free tier at 5 RCU/WCU).
    - "PAY_PER_REQUEST": charged per operation (~$1.25/million writes). NOT free.
    Default is PROVISIONED to guarantee $0 cost on the AWS free tier.
  EOT
  type    = string
  default = "PROVISIONED"

  validation {
    condition     = contains(["PROVISIONED", "PAY_PER_REQUEST"], var.billing_mode)
    error_message = "billing_mode must be either PROVISIONED or PAY_PER_REQUEST."
  }
}

variable "read_capacity" {
  description = "RCU for PROVISIONED mode. 5 is well within the 25 RCU free tier allowance."
  type        = number
  default     = 5
}

variable "write_capacity" {
  description = "WCU for PROVISIONED mode. 5 is well within the 25 WCU free tier allowance."
  type        = number
  default     = 5
}

variable "telemetry_table_name" {
  description = "Name of the DynamoDB table for successful sync records"
  type        = string
  default     = "telemetry-records"
}

variable "failed_packets_table_name" {
  description = "Name of the DynamoDB table for dead-lettered (failed) records"
  type        = string
  default     = "failed-packets"
}

variable "environment" {
  description = "Deployment environment tag (dev, staging, prod)"
  type        = string
  default     = "dev"
}
