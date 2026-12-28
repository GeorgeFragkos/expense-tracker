// Saves a file on this device. Returns "saved", "cancelled", or "tap" when the phone needs another tap first.
export async function saveFile(name, type, content) {
    const file = new File([content], name, { type });

    // An app on the iPhone home screen has no download list, so use the share sheet, which can save to Files.
    if (navigator.standalone && navigator.canShare?.({ files: [file] })) {
        try {
            await navigator.share({ files: [file] });
            return "saved";
        } catch (error) {
            if (error.name === "AbortError") {
                return "cancelled";
            }

            // The iPhone opens the sheet only shortly after a tap, and a slow download can take longer.
            if (error.name === "NotAllowedError") {
                return "tap";
            }

            throw error;
        }
    }

    const link = document.createElement("a");
    link.href = URL.createObjectURL(file);
    link.download = name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 60000);
    return "saved";
}
