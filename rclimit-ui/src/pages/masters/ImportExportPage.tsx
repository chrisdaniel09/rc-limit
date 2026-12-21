import { useMemo, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { ArrowRight, CheckCircle2, Download, FileSpreadsheet, RotateCcw, Upload } from 'lucide-react';
import { apiDownloadBlob, apiUpload } from '@/api/client';
import { useAuth } from '@/hooks/useAuth';
import { useFetch } from '@/hooks/useFetch';
import Badge from '@/components/Badge';
import { Alert } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Combobox } from '@/components/ui/combobox';
import { Card, Empty, EmptyState } from '@/components/ui/feedback';
import { Field } from '@/components/ui/field';
import { Select } from '@/components/ui/select';
import { Tabs, type TabDef } from '@/components/ui/tabs';
import { notifyError, notifySuccess } from '@/components/ui/toast';
import { PageHeader } from '@/layouts/templates';
import { formatDate, formatPhone } from '@/lib/format';
import { cn } from '@/lib/cn';
import type { ProductType } from '../leads/productTypes';
import { LEAD_SOURCES, type StaffUser } from '../leads/leadShared';

interface AllocationSuggestion {
  rawValue: string;
  rowCount: number;
  status: 'MATCHED' | 'AMBIGUOUS' | 'UNMATCHED';
  suggestedUserId: string | null;
  suggestedUserName: string | null;
}

interface RowError {
  rowNumber: number;
  serialNo: string | null;
  reference: string | null;
  applicantName: string | null;
  reason: string;
}

interface SampleRow {
  rowNumber: number;
  serialNo: string | null;
  applicantName: string | null;
  phone: string | null;
  referenceNumber: string | null;
  allocation: string | null;
  vehicleClass: string | null;
  financerName: string | null;
  vehicleMakerName: string | null;
  vehicleModelName: string | null;
  vehiclePurchasedOn: string | null;
  yearOfManufacture: number | null;
  insuranceUpto: string | null;
  remarks: string | null;
  extraFields: Record<string, string | null>;
  rowStatus: 'NEW' | 'DUPLICATE_EXISTING' | 'DUPLICATE_IN_FILE' | 'INVALID';
}

interface ImportPreview {
  sheetName: string;
  productTypeCode: string;
  productTypeLabel: string;
  isVehicleProduct: boolean;
  totalRows: number;
  validNewCount: number;
  duplicateExistingCount: number;
  duplicateInFileCount: number;
  invalidCount: number;
  detectedHeaders: string[];
  allocations: AllocationSuggestion[];
  sampleRows: SampleRow[];
  errors: RowError[];
  totalErrorCount: number;
}

interface ImportCommitResult {
  totalRows: number;
  insertedCount: number;
  updatedCount: number;
  skippedDuplicateCount: number;
  failedCount: number;
  errors: RowError[];
}

const IMPORT_ENTITIES = [{ value: 'LEADS', label: 'Leads' }];

const DUPLICATE_OPTIONS = [
  { value: 'SKIP', label: 'Skip existing duplicates (recommended)' },
  { value: 'UPDATE', label: 'Update existing open leads' },
];

function KpiTile({ label, value, tone = 'default' }: { label: string; value: number; tone?: 'default' | 'success' | 'warning' | 'danger' }) {
  const valueClass =
    tone === 'success' ? 'text-success' : tone === 'warning' ? 'text-warning' : tone === 'danger' ? 'text-danger' : 'text-foreground';
  return (
    <div className="rounded-lg border bg-surface p-4">
      <p className="text-caption text-muted-foreground">{label}</p>
      <p className={cn('num mt-1 text-2xl font-semibold', valueClass)}>{value.toLocaleString('en-IN')}</p>
    </div>
  );
}

function downloadErrorsCsv(errors: RowError[]) {
  const escape = (v: string | number | null | undefined) => {
    const s = v == null ? '' : String(v);
    return /[",\r\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
  };
  const header = ['Row', 'S. No', 'Reference / Phone', 'Applicant', 'Reason'].join(',');
  const lines = errors.map((e) => [e.rowNumber, e.serialNo, e.reference, e.applicantName, e.reason].map(escape).join(','));
  const blob = new Blob([[header, ...lines].join('\r\n')], { type: 'text/csv;charset=utf-8;' });
  const objectUrl = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = objectUrl;
  a.download = 'leads-import-errors.csv';
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(objectUrl);
}

function rowStatusBadge(status: SampleRow['rowStatus']) {
  switch (status) {
    case 'NEW':
      return <Badge text="New" variant="success" />;
    case 'DUPLICATE_EXISTING':
      return <Badge text="Existing" variant="warning" />;
    case 'DUPLICATE_IN_FILE':
      return <Badge text="Dup in file" variant="warning" />;
    case 'INVALID':
      return <Badge text="Invalid" variant="danger" />;
  }
}

function LeadsImportSection() {
  const { data: productTypes } = useFetch<ProductType[]>('/api/v1/lead-product-types');
  const { data: users } = useFetch<StaffUser[]>('/api/v1/users/lookup');

  const [entity, setEntity] = useState('LEADS');
  const [productTypeCode, setProductTypeCode] = useState('USED_CV');
  const [leadSource, setLeadSource] = useState('EXCEL_IMPORT');
  const [duplicateStrategy, setDuplicateStrategy] = useState<'SKIP' | 'UPDATE'>('SKIP');
  const [file, setFile] = useState<File | null>(null);
  const [preview, setPreview] = useState<ImportPreview | null>(null);
  const [allocationMap, setAllocationMap] = useState<Record<string, string>>({});
  const [result, setResult] = useState<ImportCommitResult | null>(null);
  const [previewing, setPreviewing] = useState(false);
  const [committing, setCommitting] = useState(false);
  const [downloadingTemplate, setDownloadingTemplate] = useState(false);
  const [dragActive, setDragActive] = useState(false);
  const fileInputRef = useRef<HTMLInputElement | null>(null);

  const productOptions = useMemo(
    () => (productTypes ?? []).filter((p) => p.isActive).map((p) => ({ value: p.code, label: p.label })),
    [productTypes],
  );

  const selectedProduct = useMemo(
    () => productTypes?.find((p) => p.code === productTypeCode),
    [productTypes, productTypeCode],
  );

  const userOptions = useMemo(
    () => (users ?? []).map((u) => ({ value: u.userId, label: u.fullName || u.email || u.userId, secondary: u.email ?? undefined })),
    [users],
  );

  const onSelectFile = (next: File | null) => {
    if (next && !next.name.toLowerCase().endsWith('.xlsx')) {
      notifyError(new Error('Only .xlsx Excel files are supported.'), 'Unsupported file type');
      return;
    }
    setFile(next);
    setPreview(null);
    setResult(null);
  };

  const resetAll = () => {
    setFile(null);
    setPreview(null);
    setResult(null);
    setAllocationMap({});
    if (fileInputRef.current) fileInputRef.current.value = '';
  };

  const handleDownloadTemplate = async () => {
    setDownloadingTemplate(true);
    try {
      await apiDownloadBlob(
        `/api/v1/leads/import/template?productTypeCode=${encodeURIComponent(productTypeCode)}`,
        `leads-import-template-${productTypeCode.toLowerCase()}.xlsx`,
      );
    } catch (err) {
      notifyError(err, 'Could not download the template');
    } finally {
      setDownloadingTemplate(false);
    }
  };

  const handlePreview = async () => {
    if (!file) return;
    setPreviewing(true);
    try {
      const form = new FormData();
      form.append('file', file);
      form.append('productTypeCode', productTypeCode);
      const res = await apiUpload<{ data: ImportPreview }>('/api/v1/leads/import/preview', form);
      setPreview(res.data);
      const initialAlloc: Record<string, string> = {};
      for (const a of res.data.allocations) {
        initialAlloc[a.rawValue] = a.suggestedUserId ?? '';
      }
      setAllocationMap(initialAlloc);
    } catch (err) {
      notifyError(err, 'Could not preview this Excel file');
    } finally {
      setPreviewing(false);
    }
  };

  const handleCommit = async () => {
    if (!file || !preview) return;
    setCommitting(true);
    try {
      const form = new FormData();
      form.append('file', file);
      form.append('productTypeCode', preview.productTypeCode);
      form.append('leadSource', leadSource);
      form.append('duplicateStrategy', duplicateStrategy);
      if (Object.keys(allocationMap).length > 0) {
        form.append('allocationMapJson', JSON.stringify(allocationMap));
      }
      const res = await apiUpload<{ data: ImportCommitResult }>('/api/v1/leads/import', form);
      setResult(res.data);
      notifySuccess(`Imported ${res.data.insertedCount.toLocaleString('en-IN')} leads`);
    } catch (err) {
      notifyError(err, 'Import failed');
    } finally {
      setCommitting(false);
    }
  };

  const actionableCount = preview
    ? preview.validNewCount + (duplicateStrategy === 'UPDATE' ? preview.duplicateExistingCount : 0)
    : 0;

  if (result) {
    return (
      <div className="space-y-4">
        <Card
          title="Import complete"
          description={`Processed ${result.totalRows.toLocaleString('en-IN')} rows from ${file?.name ?? 'the uploaded file'}.`}
          actions={
            <div className="flex flex-wrap gap-2">
              {result.errors.length > 0 && (
                <Button variant="outline" size="sm" icon={Download} onClick={() => downloadErrorsCsv(result.errors)}>
                  Download error report
                </Button>
              )}
              <Button variant="outline" size="sm" icon={RotateCcw} onClick={resetAll}>
                Import another file
              </Button>
              <Button size="sm" icon={ArrowRight} asChild>
                <Link to="/leads">View leads</Link>
              </Button>
            </div>
          }
        >
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
            <KpiTile label="Inserted" value={result.insertedCount} tone="success" />
            <KpiTile label="Updated" value={result.updatedCount} />
            <KpiTile label="Skipped duplicates" value={result.skippedDuplicateCount} tone="warning" />
            <KpiTile label="Failed" value={result.failedCount} tone={result.failedCount > 0 ? 'danger' : 'default'} />
          </div>
        </Card>

        {result.errors.length > 0 && (
          <Card title={`Failed rows (${result.errors.length})`} flush>
            <div className="max-h-80 overflow-auto">
              <table className="w-full text-sm">
                <thead className="bg-muted text-left text-label text-muted-foreground">
                  <tr>
                    <th className="h-10 px-cell font-medium">Row</th>
                    <th className="px-cell font-medium">S. No</th>
                    <th className="px-cell font-medium">Reference / Phone</th>
                    <th className="px-cell font-medium">Applicant</th>
                    <th className="px-cell font-medium">Reason</th>
                  </tr>
                </thead>
                <tbody className="divide-y">
                  {result.errors.slice(0, 100).map((e) => (
                    <tr key={`${e.rowNumber}-${e.reference ?? ''}`} className="h-row">
                      <td className="num px-cell">{e.rowNumber}</td>
                      <td className="num px-cell">{e.serialNo ?? <Empty />}</td>
                      <td className="id-mono px-cell">{e.reference ?? <Empty />}</td>
                      <td className="px-cell">{e.applicantName ?? <Empty />}</td>
                      <td className="px-cell text-danger">{e.reason}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        )}
      </div>
    );
  }

  return (
    <div className="space-y-4">
      <Card
        title="Upload Excel file"
        description="Validate rows and map staff allocations before anything is saved."
        actions={
          <Button
            variant="outline"
            size="sm"
            icon={Download}
            loading={downloadingTemplate}
            loadingText="Downloading…"
            onClick={() => void handleDownloadTemplate()}
          >
            Download template (.xlsx)
          </Button>
        }
      >
        <div className="space-y-4">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
            <Field label="Module">
              <Select value={entity} onValueChange={setEntity} options={IMPORT_ENTITIES} disabled={Boolean(preview)} />
            </Field>
            <Field label="Financial requirement" hint="Template columns and validation match this requirement.">
              <Select
                value={productTypeCode}
                onValueChange={(v) => { setProductTypeCode(v); setPreview(null); }}
                options={productOptions.length > 0 ? productOptions : [{ value: 'USED_CV', label: 'Used Commercial Vehicle' }]}
              />
            </Field>
            <Field label="Lead source">
              <Select value={leadSource} onValueChange={setLeadSource} options={LEAD_SOURCES} />
            </Field>
            <Field label="When a duplicate is found">
              <Select
                value={duplicateStrategy}
                onValueChange={(v) => setDuplicateStrategy(v as 'SKIP' | 'UPDATE')}
                options={DUPLICATE_OPTIONS}
              />
            </Field>
          </div>

          <div
            onDragOver={(e) => { e.preventDefault(); setDragActive(true); }}
            onDragLeave={() => setDragActive(false)}
            onDrop={(e) => {
              e.preventDefault();
              setDragActive(false);
              onSelectFile(e.dataTransfer.files?.[0] ?? null);
            }}
            className={cn(
              'flex flex-col items-center justify-center gap-2 rounded-lg border border-dashed p-6 text-center transition-colors',
              dragActive ? 'border-primary bg-primary-subtle' : 'bg-muted/40',
            )}
          >
            <FileSpreadsheet className="size-8 text-muted-foreground" aria-hidden />
            {file ? (
              <>
                <p className="text-sm font-medium text-foreground">{file.name}</p>
                <p className="text-caption text-muted-foreground">
                  {(file.size / 1024).toFixed(1)} KB · Ready to preview
                </p>
                <div className="mt-1 flex gap-2">
                  <Button variant="outline" size="sm" onClick={() => fileInputRef.current?.click()}>
                    Choose another file
                  </Button>
                  <Button size="sm" icon={Upload} loading={previewing} loadingText="Reading Excel…" onClick={() => void handlePreview()}>
                    Preview import
                  </Button>
                </div>
              </>
            ) : (
              <>
                <p className="text-sm font-medium text-foreground">Drop an .xlsx file here, or browse from your computer</p>
                <p className="text-caption text-muted-foreground">Up to 20 MB · Supports calling sheets and downloaded templates</p>
                <Button variant="outline" size="sm" className="mt-1" onClick={() => fileInputRef.current?.click()}>
                  Select .xlsx file
                </Button>
              </>
            )}
            <input
              ref={fileInputRef}
              type="file"
              accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
              className="hidden"
              onChange={(e) => onSelectFile(e.target.files?.[0] ?? null)}
            />
          </div>
        </div>
      </Card>

      {preview && (
        <>
          <Card
            title={`Preview · ${preview.sheetName}`}
            description={`${preview.productTypeLabel} · ${preview.detectedHeaders.length} columns detected`}
            actions={
              <div className="flex flex-wrap gap-2">
                <Button variant="outline" size="sm" onClick={resetAll} disabled={committing}>
                  Cancel
                </Button>
                <Button
                  size="sm"
                  icon={CheckCircle2}
                  disabled={actionableCount === 0}
                  loading={committing}
                  loadingText="Importing…"
                  onClick={() => void handleCommit()}
                >
                  Confirm & import ({actionableCount.toLocaleString('en-IN')})
                </Button>
              </div>
            }
          >
            <div className="space-y-4">
              <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
                <KpiTile label="Total rows" value={preview.totalRows} />
                <KpiTile label="Ready to insert" value={preview.validNewCount} tone="success" />
                <KpiTile
                  label={duplicateStrategy === 'UPDATE' ? 'Existing to update' : 'Duplicates (will skip)'}
                  value={preview.duplicateExistingCount + preview.duplicateInFileCount}
                  tone="warning"
                />
                <KpiTile label="Invalid rows" value={preview.invalidCount} tone={preview.invalidCount > 0 ? 'danger' : 'default'} />
              </div>

              {preview.duplicateInFileCount > 0 && (
                <Alert tone="warning" title={`${preview.duplicateInFileCount} duplicate rows inside this file`}>
                  Only the first occurrence of each duplicate in the spreadsheet will be imported; later repeats are skipped.
                </Alert>
              )}

              {actionableCount === 0 && (
                <Alert tone="info" title="Nothing new to import">
                  All rows in this file are either invalid or already exist. Switch duplicate handling to “Update existing open leads” if you want to refresh existing records.
                </Alert>
              )}
            </div>
          </Card>

          {preview.allocations.length > 0 && (
            <Card
              title="Staff allocation mapping"
              description="Review how values in the Allocation column map to users in your team. Leave blank to keep leads unassigned."
              flush
            >
              <div className="overflow-x-auto">
                <table className="w-full text-sm">
                  <thead className="bg-muted text-left text-label text-muted-foreground">
                    <tr>
                      <th className="h-10 px-cell font-medium">Excel allocation</th>
                      <th className="px-cell text-right font-medium">Rows</th>
                      <th className="px-cell font-medium">Auto-match</th>
                      <th className="px-cell font-medium">Assign to user</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y">
                    {preview.allocations.map((alloc) => (
                      <tr key={alloc.rawValue} className="h-row">
                        <td className="px-cell font-medium">{alloc.rawValue}</td>
                        <td className="num px-cell text-right">{alloc.rowCount.toLocaleString('en-IN')}</td>
                        <td className="px-cell">
                          {alloc.status === 'MATCHED' ? (
                            <Badge text="Matched" variant="success" />
                          ) : alloc.status === 'AMBIGUOUS' ? (
                            <Badge text="Multiple matches" variant="warning" />
                          ) : (
                            <Badge text="Unmatched" variant="neutral" />
                          )}
                        </td>
                        <td className="min-w-64 px-cell py-2">
                          <Combobox
                            value={allocationMap[alloc.rawValue] ?? ''}
                            onValueChange={(val) => setAllocationMap((prev) => ({ ...prev, [alloc.rawValue]: val }))}
                            options={userOptions}
                            selectedLabel={
                              users?.find((u) => u.userId === allocationMap[alloc.rawValue])?.fullName
                              ?? alloc.suggestedUserName
                              ?? undefined
                            }
                            placeholder="Leave unassigned"
                            clearable
                          />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Card>
          )}

          {preview.errors.length > 0 && (
            <Card
              title={`Validation errors (${preview.totalErrorCount.toLocaleString('en-IN')})`}
              description={preview.totalErrorCount > preview.errors.length ? `Showing first ${preview.errors.length} errors.` : 'These rows will be skipped during import.'}
              flush
            >
              <div className="max-h-72 overflow-auto">
                <table className="w-full text-sm">
                  <thead className="bg-muted text-left text-label text-muted-foreground">
                    <tr>
                      <th className="h-10 px-cell font-medium">Row</th>
                      <th className="px-cell font-medium">S. No</th>
                      <th className="px-cell font-medium">Reference / Phone</th>
                      <th className="px-cell font-medium">Applicant</th>
                      <th className="px-cell font-medium">Reason</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y">
                    {preview.errors.map((e) => (
                      <tr key={`${e.rowNumber}-${e.serialNo ?? ''}`} className="h-row">
                        <td className="num px-cell">{e.rowNumber}</td>
                        <td className="num px-cell">{e.serialNo ?? <Empty />}</td>
                        <td className="id-mono px-cell">{e.reference ?? <Empty />}</td>
                        <td className="px-cell">{e.applicantName ?? <Empty />}</td>
                        <td className="px-cell text-danger">{e.reason}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Card>
          )}

          <Card
            title={`Sample parsed rows (first ${preview.sampleRows.length} of ${preview.totalRows.toLocaleString('en-IN')})`}
            flush
          >
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="bg-muted text-left text-label text-muted-foreground">
                  <tr>
                    <th className="h-10 px-cell font-medium">Row</th>
                    <th className="px-cell font-medium">Status</th>
                    <th className="px-cell font-medium">Applicant</th>
                    <th className="px-cell font-medium">Mobile</th>
                    {preview.isVehicleProduct ? (
                      <>
                        <th className="px-cell font-medium">Reg. No</th>
                        <th className="px-cell font-medium">Vehicle class</th>
                        <th className="px-cell font-medium">Financer</th>
                        <th className="px-cell font-medium">Maker</th>
                        <th className="px-cell font-medium">Model</th>
                        <th className="px-cell font-medium">Purchased</th>
                        <th className="px-cell font-medium">YOM</th>
                        <th className="px-cell font-medium">Insurance upto</th>
                      </>
                    ) : (
                      (selectedProduct?.fieldSchema ?? []).map((f) => (
                        <th key={f.key} className="px-cell font-medium">{f.label}</th>
                      ))
                    )}
                    <th className="px-cell font-medium">Allocation</th>
                  </tr>
                </thead>
                <tbody className="divide-y">
                  {preview.sampleRows.map((r) => (
                    <tr key={r.rowNumber} className="h-row">
                      <td className="num px-cell">{r.rowNumber}</td>
                      <td className="px-cell">{rowStatusBadge(r.rowStatus)}</td>
                      <td className="whitespace-nowrap px-cell">{r.applicantName ?? <Empty />}</td>
                      <td className="num whitespace-nowrap px-cell">{r.phone ? formatPhone(r.phone) : <Empty />}</td>
                      {preview.isVehicleProduct ? (
                        <>
                          <td className="id-mono whitespace-nowrap px-cell">{r.referenceNumber ?? <Empty />}</td>
                          <td className="whitespace-nowrap px-cell">{r.vehicleClass ?? <Empty />}</td>
                          <td className="whitespace-nowrap px-cell">{r.financerName ?? <Empty />}</td>
                          <td className="whitespace-nowrap px-cell">{r.vehicleMakerName ?? <Empty />}</td>
                          <td className="whitespace-nowrap px-cell">{r.vehicleModelName ?? <Empty />}</td>
                          <td className="num whitespace-nowrap px-cell">{r.vehiclePurchasedOn ? formatDate(r.vehiclePurchasedOn) : <Empty />}</td>
                          <td className="num px-cell">{r.yearOfManufacture ?? <Empty />}</td>
                          <td className="num whitespace-nowrap px-cell">{r.insuranceUpto ? formatDate(r.insuranceUpto) : <Empty />}</td>
                        </>
                      ) : (
                        (selectedProduct?.fieldSchema ?? []).map((f) => (
                          <td key={f.key} className="whitespace-nowrap px-cell">{r.extraFields[f.key] ?? <Empty />}</td>
                        ))
                      )}
                      <td className="whitespace-nowrap px-cell">{r.allocation ?? <Empty />}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        </>
      )}
    </div>
  );
}

export default function ImportExportPage() {
  const { hasRight } = useAuth();
  const canImport = hasRight('leads.import');
  const canExport = hasRight('leads.export');

  const tabs: TabDef[] = [
    {
      value: 'import',
      label: 'Import',
      hidden: !canImport,
      content: <LeadsImportSection />,
    },
    {
      value: 'export',
      label: 'Export',
      hidden: !canExport,
      content: (
        <Card title="Export data" description="Download filtered records as Excel spreadsheets.">
          <EmptyState
            icon={Download}
            title="Leads Excel export coming soon"
            description="Your account has export access. Leads export will be wired here next."
          />
        </Card>
      ),
    },
  ];

  return (
    <div className="space-y-5">
      <PageHeader
        title="Import / Export"
        description="Bulk import leads from Excel spreadsheets or export records."
      />
      <Tabs tabs={tabs} param="tab" />
    </div>
  );
}
