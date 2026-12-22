# Origin Desk

## Overview

Use Origin Desk, a local .NET website, to check images, audio, video and documents for provenance from Microsoft AI systems. You can view human-created and AI-generated exhibits side by side for each type of content. The site keeps each exhibit's source separate from Azure's result. Use the inspection panel to compare an original file with a copy from a publishing workflow.

The code and documentation use the [MIT licence](LICENSE). Downloaded exhibits keep the licences listed below. The MIT licence does not cover those exhibits, locally generated media, or the Azure services you use with the app.

## Architecture

```mermaid
flowchart LR
    Browser["Local browser"] --> App["ASP.NET Core"]
    App --> Foundry["Foundry text and image generation"]
    App --> Speech["Azure Speech audio and avatar video"]
    App --> Container["Private Blob container"]
    App --> Detector["Content Safety provenance API"]
    Detector --> Container
    App --> Monitor["Application Insights"]
    Foundry --> Monitor
    Monitor --> Logs["Log Analytics"]
```

The app sends a private Blob URL to Content Safety, which uses its managed identity to read the file. The app waits for the result and tries to delete the temporary blob. The storage lifecycle rule deletes any blobs the app leaves behind. You can see the result next to the exhibit and the signal details below the caption. Upload a publishing copy as a separate file. The comparison covers only signals Azure found in the original.

The app uses [`ContentProvenanceClient`](https://learn.microsoft.com/dotnet/api/azure.ai.contentsafety.contentprovenanceclient?view=azure-dotnet-preview) from the prerelease [`Azure.AI.ContentSafety` 1.1.0-beta.1](https://www.nuget.org/packages/Azure.AI.ContentSafety/1.1.0-beta.1) to submit file checks and poll for results with Microsoft Entra ID. The stable .NET package does not expose provenance detection. For an alternative to the prerelease SDK, use the [file provenance REST API](https://learn.microsoft.com/azure/foundry/responsible-ai/content-safety/how-to-provenance-detection).

## Prerequisites

| Tool | Minimum version |
|---|---|
| [.NET SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | 10.0.400 |
| [Azure Developer CLI](https://learn.microsoft.com/azure/developer/azure-developer-cli/install-azd) | 1.40 |
| [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) | 2.76 |

Check [available model quota](https://learn.microsoft.com/azure/foundry/openai/how-to/quota) in the Azure subscription and region you plan to use. The template creates these deployments:

| Model | Version | Deployment SKU | Required capacity | Used for |
|---|---|---|---|---|
| `gpt-5-mini` | `2025-08-07` | `DataZoneStandard` | 1 unit | Text generation with `RequestControlled` watermarking |
| `gpt-image-1.5` | `2025-12-16` | `DataZoneStandard` | 1 unit | Image generation |

Choose any region that supports both model deployments, Content Safety file provenance, and Speech text-to-speech and batch avatar generation. The template uses the region you select in `azd up`.

The deployer needs **Owner**, or **Contributor** and **Role Based Access Control Administrator**, at subscription scope to create the resource group, services and role assignments. To run the app, sign in with Azure CLI to the deployment tenant.

Set `AZURE_DEVELOPER_IP` in the azd environment to your public-facing client IPv4 address with `/32`, as seen by Azure from the network where you run the app. If you omit this value, provisioning leaves the route from your computer closed. The Content Safety managed identity uses a separate Azure subscription rule and a container-scoped role.

## Getting started

1. Install the prerequisites.
2. Sign in: `azd auth login`.
3. Run `azd up` and select your subscription and a region that meets the prerequisites. This creates the Azure resources and prepares the local exhibit files.
4. Run `dotnet run --project src/ContentProvenance` and open [localhost:5082](http://localhost:5082).

## Monitoring

In Application Insights, open Application Map and find `content-provenance`. Use Transaction search to inspect file-check and generation spans. To see which Application Insights resource receives Foundry telemetry, open the Foundry project connection. The app does not run a Foundry agent.

The local app uses Entra ID for telemetry and keeps all traces. It excludes file contents, prompts, model output and signed URLs from telemetry. The Azure resources send service diagnostics to Log Analytics.

## Identities and roles

| Identity | Type | Role | Scope | Reason | Narrower option considered |
|---|---|---|---|---|---|
| Deployer | Human | Contributor and Role Based Access Control Administrator, or Owner | Subscription | Creates the resource group and assigns the roles below | A different deployment design could narrow this to an existing resource group with delegated access |
| Local operator | Human | Cognitive Services User | Content Safety account | Calls the file provenance API | The API guide names this role. There is no narrower detector role |
| Local operator | Human | Cognitive Services OpenAI User | Foundry account | Calls the image and text deployments | Reader cannot make inference calls |
| Local operator | Human | Cognitive Services Speech User | Speech account | Calls text-to-speech with Entra ID | Reader cannot synthesise audio |
| Local operator | Human | Storage Blob Data Contributor | Input container | Uploads and deletes temporary files | Storage Blob Data Reader cannot write or delete |
| Local operator | Human | Monitoring Metrics Publisher | Application Insights component | Sends local telemetry | Reader cannot publish telemetry |
| Content Safety | Workload | Storage Blob Data Reader | Input container | Reads the file the app asks Content Safety to check | The container is the narrowest scope this deployment uses for temporary files |
| Foundry project | Workload | Monitoring Metrics Publisher | Application Insights component | Sends project telemetry through the configured connection | Reader cannot publish telemetry |
| Telemetry reader | Human | Log Analytics Reader | Workspace | Reads the app and service logs | This role is separate from application access |

The app uses a standard Entra bearer token for the Speech batch-avatar endpoint and the Speech-specific bearer format for text-to-speech. This deployment disables key authentication on the Speech resource.

## Clean up

Run `azd down --purge` from the repository root to remove the Azure resources. The command leaves the local exhibit files in the app's Git-ignored `.local/exhibits` folder.

## Known limitations

| Current behaviour | Alternative or prerequisite |
|---|---|
| The public file detector checks for supported signals. It cannot detect all AI content or establish authorship or trustworthiness. | Keep the exhibit's known origin separate from the detector response. Limit your conclusions to the signals the service reports. |
| You can request a watermark when generating free-form text. The app does not call the [approval-gated text detector](https://learn.microsoft.com/azure/foundry/responsible-ai/content-safety/provenance-disclosure#free-form-text-detection). | Use **Request text detection access** on the Text page. After approval, obtain the endpoint, authentication requirements, and request and response format before connecting the app. A document check does not verify a free-form text watermark. |
| For the AI-generated Word exhibit, the demo packages a saved Foundry passage on your computer. Copilot did not create the document. A document check cannot verify the passage's free-form text watermark. | To test a positive Copilot document, upload a rights-cleared original from Microsoft 365 Copilot. |
| Content Safety cannot join the Network Security Perimeter, so the Storage profile allows the deployment subscription. Entra RBAC limits the detector's read access to the input container. | Reassess the network route when the service supports resource-level perimeter association. Keep the container private. |
| The app checks the publishing copy you provide and leaves the source files unchanged. | Use the output of the publishing workflow you want to test. |
| The website runs on localhost and uses your signed-in Azure identity. It has no user sign-in or tenant isolation of its own. | Run it on your computer. Add authentication, authorisation, and workload credentials before hosting it for other users. |

In a live test, the detector reported a watermark and C2PA for a Foundry image. It reported a watermark for Speech audio and C2PA for a Speech avatar video. It found no supported signals in the four human-created file controls. These results cover the files in that run. The run did not include a free-form text check or a positive Copilot document.

### Creative Commons exhibits

| Modality | Human-created control | Licence and preparation |
|---|---|---|
| Image | [Fronalpstock big.jpg](https://commons.wikimedia.org/wiki/File:Fronalpstock_big.jpg), Hannes Röst | CC BY-SA 3.0. Use the original for detection and the resized image as a preview. |
| Text | [2005 Atlantic hurricane season, revision 218080365](https://en.wikipedia.org/w/index.php?title=2005_Atlantic_hurricane_season&oldid=218080365), Wikipedia contributors | CC BY-SA 4.0. Use the article's introduction as plain text. |
| Audio | [Spoken Wikipedia](https://commons.wikimedia.org/wiki/File:En-1878_North_Lancashire_by-election-article.ogg), AustinTi and Wikipedia contributors | CC BY-SA 3.0. Use Wikimedia's MP3 transcode. |
| Video | [Flower clip](https://github.com/mdn/interactive-examples/blob/9991b045e1561681d3ffc66215b92f68531ec97b/live-examples/media/cc0-videos/flower.mp4), hosted by MDN Web Docs | CC0 1.0. Use the published short MP4. |
| Documents | Word edition of the same Wikipedia excerpt | CC BY-SA 4.0. The export produces the same document from the same input without using AI. |

To prepare the human-created exhibits without Azure, run `dotnet run --project scripts/azd/Setup -- exhibits` from the repository root and start the website.

To pair an exhibit with an Azure original for local use, download the original to `.local/generated` in the app project. If you have rights to release an AI exhibit under Creative Commons, put the unchanged original in `.local/exhibits`. Use the name that matches the exhibit: `foundry-landscape.png`, `foundry-passage.txt`, `speech-reading.wav`, `speech-avatar.mp4`, or `copilot-document.docx`.

For a licensed exhibit, put a `.licence.txt` file in the same folder and give it the same base name. Include the source, creator and authorised licence or dedication. The app does not license files on your behalf.
