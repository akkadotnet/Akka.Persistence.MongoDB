# Azure Pipelines Build Files
These `.yaml` files are used by Windows Azure DevOps Pipelines to help execute the following types of builds:

- Pull request validation on Linux (Mono / .NET Core)
- Pull request validation on Windows (.NET Framework / .NET Core)

[Publish NuGet](../.github/workflows/publish_nuget.yml) publishes packages and creates the GitHub release when a release tag is pushed. For an existing tag, including a maintenance release tag, run the workflow from `dev` and enter the tag.
