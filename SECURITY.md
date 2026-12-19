# Security policy

## Supported versions

The project is pre-release and built in milestones ([docs/plan.md](docs/plan.md)). Fixes are made on `main` only.

## Reporting a vulnerability

Do not open a public issue for a vulnerability.

Use GitHub's private reporting: on the repository page, open the **Security** tab and choose **Report a vulnerability**. If that option is not shown, open a public issue that says only that you have a security report and asks for a private way to send it. Put no details in it. The maintainer will reply there.

Please include what you found, how to reproduce it, the version or commit, and your OS and .NET and Node versions. Do not include real secrets or other people's data.

This is a one-person project, so there is no guaranteed response time. Reports are read and answered as soon as the maintainer can.

## What is in scope

The platform ingests repositories and serves their contents to AI agents, so the areas that matter most are:

- Workspace isolation: any way to read or write another workspace's records, or to skip authorization before retrieval.
- Secrets: credentials being logged, stored, or sent to an external model without redaction.
- The MCP and REST interfaces: unbounded output, injection through ingested content, or tools that bypass the Application layer.
- The TypeScript analyzer process and the git connector, which run on untrusted repository content.

Problems in the AI clients, models or other third-party services belong with their vendors.
