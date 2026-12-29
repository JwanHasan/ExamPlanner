import { useState } from "react";
import { exportSchedule } from "../../api/features/calendar/scheduleApi.ts";
import { getErrorMessage } from "../../api/errorHandler.ts";

interface ExportPlanButtonProps {
    planId: number;
    planName: string;
}

// Downloads the anonymized Excel file of one plan.
const ExportPlanButton = ({ planId, planName }: ExportPlanButtonProps) => {
    const [exporting, setExporting] = useState(false);
    const [error, setError] = useState<string | null>(null);

    const download = async () => {
        setExporting(true);
        setError(null);

        try {
            const { blob, fileName } = await exportSchedule(planId);
            const url = URL.createObjectURL(blob);
            const link = document.createElement("a");
            link.href = url;
            link.download = fileName;
            link.click();
            URL.revokeObjectURL(url);
        } catch (err) {
            setError(getErrorMessage(err));
        } finally {
            setExporting(false);
        }
    };

    return (
        <>
            <button
                type="button"
                className="via-button-secondary via-button-small"
                aria-label={`Export ${planName} to Excel`}
                disabled={exporting}
                onClick={download}
            >
                {exporting ? "Exporting…" : "Export to Excel"}
            </button>
            {error && <p role="alert" className="export-error">{error}</p>}
        </>
    );
};

export default ExportPlanButton;
