// 🔑 Replace with your IoT Central device connection string
using Microsoft.Azure.Devices.Client;
using Microsoft.Azure.Devices.Client.Transport;
using Microsoft.Azure.Devices.Provisioning.Client;
using Microsoft.Azure.Devices.Provisioning.Client.Transport;
using Microsoft.Azure.Devices.Shared;


// 🔑 Values from IoT Central → Devices → {your device} → Connect
string idScope = "";
string deviceId = "";
string deviceKey = "";

// 1️⃣ Provision the device through DPS
var security = new SecurityProviderSymmetricKey(deviceId, deviceKey, null);
var transport = new ProvisioningTransportHandlerMqtt();
var provisioningClient = ProvisioningDeviceClient.Create(
    "global.azure-devices-provisioning.net",
    idScope,
    security,
    transport);

Console.WriteLine("Provisioning device with IoT Central...");
var result = await provisioningClient.RegisterAsync();

if (result.Status != ProvisioningRegistrationStatusType.Assigned)
{
    Console.WriteLine($"❌ Registration failed: {result.Status}");
    return;
}

Console.WriteLine($"✅ Assigned to IoT Hub: {result.AssignedHub}");

// 2️⃣ Connect to IoT Hub
var auth = new DeviceAuthenticationWithRegistrySymmetricKey(deviceId, deviceKey);
using var deviceClient = DeviceClient.Create(result.AssignedHub, auth, TransportType.Mqtt);

Console.WriteLine("Device client created.");


// Path to file you want to upload
string filePath = "test.txt";
string fileName = Path.GetFileNameWithoutExtension(filePath);
string extension = Path.GetExtension(filePath);
string timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
string blobName = $"{fileName}_{timestamp}{extension}";

// Step 1: Ask IoT Hub for a SAS URI
var fileUploadSasUriRequest = new FileUploadSasUriRequest { BlobName = blobName };

Console.WriteLine($"Requesting SAS URI for {fileName}...");
var sasUriResponse = await deviceClient.GetFileUploadSasUriAsync(fileUploadSasUriRequest);
var blobUri = sasUriResponse.GetBlobUri();
Console.WriteLine($"Received SAS URI: {blobUri}");

// Step 2: Upload file to blob storage using SAS URI
bool uploadSucceeded = true;
using var httpClient = new HttpClient();

try
{
    using var fileStream = File.OpenRead(filePath);
    var content = new StreamContent(fileStream);

    // Required header for Azure Blob Storage uploads
    content.Headers.Add("x-ms-blob-type", "BlockBlob");

    var putResult = await httpClient.PutAsync(
        blobUri,
        content
    );

    putResult.EnsureSuccessStatusCode();
    Console.WriteLine("File uploaded to blob storage.");
}
catch (Exception ex)
{
    Console.WriteLine($"File upload failed: {ex.Message}");
    uploadSucceeded = false;
}

// Step 3: Notify IoT Hub of upload completion
var completionNotification = new FileUploadCompletionNotification
{
    CorrelationId = sasUriResponse.CorrelationId,
    IsSuccess = uploadSucceeded,
    StatusCode = uploadSucceeded ? 200 : 500,
    StatusDescription = uploadSucceeded ? "Success" : "Failed"
};

await deviceClient.CompleteFileUploadAsync(completionNotification);
Console.WriteLine("Upload notification sent to IoT Hub.");

await deviceClient.CloseAsync();
Console.WriteLine("Device client closed.");
