import type { ActionRun, ProductAction, ProductField } from './productTypes';

export interface LeadVehicleDetail {
  vehicleClass: string | null;
  financerName: string | null;
  vehicleMakerName: string | null;
  vehicleModelName: string | null;
  vehiclePurchasedOn: string | null;
  yearOfManufacture: number | null;
  insuranceUpto: string | null;
}

export interface LeadListItem {
  leadId: string;
  applicantName: string;
  whatsappPhoneNumber: string;
  contactPhone: string | null;
  productTypeCode: string;
  referenceNumber: string | null;
  leadSource: string;
  referredByUserId: string | null;
  referredByUserName: string | null;
  leadStatus: string;
  notes: string | null;
  assignedToUserId: string | null;
  assignedToUserName: string | null;
  convertedCustomerId: string | null;
  createdAt: string;
  cibilCheckStatus?: string | null;
  rcCheckStatus?: string | null;
  vehicleClass?: string | null;
  financerName?: string | null;
  vehicleMakerName?: string | null;
  vehicleModelName?: string | null;
  vehiclePurchasedOn?: string | null;
  yearOfManufacture?: number | null;
  insuranceUpto?: string | null;
  productDetails?: Record<string, string | number | null> | null;
}

export interface LeadDetail {
  leadId: string;
  applicantName: string;
  whatsappPhoneNumber: string;
  contactPhone: string | null;
  leadSource: string;
  referredByUserId: string | null;
  referredByUserName: string | null;
  leadStatus: string;
  notes: string | null;
  assignedToUserId: string | null;
  assignedToUserName: string | null;
  convertedCustomerId: string | null;
  convertedAt: string | null;
  convertedCustomerName: string | null;
  isLocked: boolean;
  createdAt: string;
  productTypeCode: string;
  referenceNumber: string | null;
  productDetails: Record<string, string | number | null>;
  fieldSchema: ProductField[];
  configuredActions: ProductAction[];
  actionHistory: ActionRun[];
  commentCount?: number;
  vehicleDetail?: LeadVehicleDetail | null;
}

export interface StaffUser {
  userId: string;
  fullName: string | null;
  email?: string | null;
}

export const LEAD_SOURCES = [
  { value: 'EXCEL_IMPORT', label: 'Excel import' },
  { value: 'WHATSAPP', label: 'WhatsApp' },
  { value: 'INSTAGRAM', label: 'Instagram' },
  { value: 'CALL_IN', label: 'Call-in' },
  { value: 'WALK_IN', label: 'Walk-in' },
  { value: 'REFERRAL', label: 'Referral' },
  { value: 'WEBSITE', label: 'Website' },
  { value: 'OTHER', label: 'Other' },
];

export const sourceLabel = (code: string) => LEAD_SOURCES.find((s) => s.value === code)?.label ?? code;

// Statuses a user can set; CONVERTED is reached only by converting.
export const SETTABLE_LEAD_STATUSES = [
  { value: 'NEW', label: 'New' },
  { value: 'IN_PROGRESS', label: 'In progress' },
  { value: 'QUALIFIED', label: 'Qualified' },
  { value: 'REJECTED', label: 'Rejected' },
];

export const LEAD_STATUS_OPTIONS = [...SETTABLE_LEAD_STATUSES, { value: 'CONVERTED', label: 'Converted' }];

export const INSURANCE_EXPIRY_OPTIONS = [
  { value: 'EXPIRED', label: 'Expired' },
  { value: 'EXPIRING_30', label: 'Expiring in 30 days' },
  { value: 'EXPIRING_60', label: 'Expiring in 60 days' },
];

export const UNASSIGNED = 'UNASSIGNED';

export interface InsuranceExpiryAlert {
  tone: 'danger' | 'warning' | null;
  label: string | null;
  daysRemaining: number;
}

/**
 * Evaluates a YYYY-MM-DD insurance expiry date against today's local date.
 * Expired -> danger; expiring within 30 days -> warning; beyond 30 days -> null tone.
 */
export function getInsuranceExpiryAlert(insuranceUpto: string | null | undefined): InsuranceExpiryAlert | null {
  if (!insuranceUpto) return null;
  const parts = insuranceUpto.slice(0, 10).split('-').map(Number);
  if (parts.length !== 3 || parts.some((n) => Number.isNaN(n))) return null;

  const target = new Date(parts[0], parts[1] - 1, parts[2]);
  const now = new Date();
  const today = new Date(now.getFullYear(), now.getMonth(), now.getDate());
  const days = Math.round((target.getTime() - today.getTime()) / 86_400_000);

  if (days < 0) return { tone: 'danger', label: 'Expired', daysRemaining: days };
  if (days === 0) return { tone: 'danger', label: 'Ends today', daysRemaining: 0 };
  if (days <= 30) return { tone: 'warning', label: `In ${days}d`, daysRemaining: days };
  return { tone: null, label: null, daysRemaining: days };
}
