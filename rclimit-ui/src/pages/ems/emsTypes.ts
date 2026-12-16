export interface EmployeeSummary {
  employeeId: string;
  employeeCode: string;
  fullName: string;
  isActive: boolean;
}

export interface LinkedUser {
  userId: string;
  fullName?: string | null;
  email?: string | null;
}

export interface Employee {
  employeeId: string;
  employeeCode: string;
  fullName: string;
  email?: string | null;
  phoneNumber?: string | null;
  designation?: string | null;
  department?: string | null;
  dateOfJoining?: string | null;
  isActive: boolean;
  linkedUsersCount: number;
  createdAt: string;
  updatedAt?: string | null;
}

export interface EmployeeDetail {
  employeeId: string;
  employeeCode: string;
  fullName: string;
  email?: string | null;
  phoneNumber?: string | null;
  designation?: string | null;
  department?: string | null;
  dateOfJoining?: string | null;
  isActive: boolean;
  createdAt: string;
  updatedAt?: string | null;
  linkedUsers: LinkedUser[];
}

export interface UserEmployeeLink {
  userId: string;
  employee: EmployeeSummary;
}

export interface MyEmsProfile {
  isEmployee: boolean;
  employee: EmployeeSummary | null;
}

export interface TimeEntry {
  timeEntryId: string;
  employeeId: string;
  employeeCode: string;
  employeeName: string;
  recordedByUserId: string;
  recordedByName?: string | null;
  closedByUserId?: string | null;
  closedByName?: string | null;
  localDate: string;
  timeInAt: string;
  timeOutAt?: string | null;
  autoCloseAt: string;
  closeReason?: 'MANUAL' | 'AUTO_DAY_END' | null;
  durationSeconds?: number | null;
  status: 'OPEN' | 'CLOSED' | 'AUTO_CLOSED';
}

export interface MyTimeStatus {
  employee: EmployeeSummary;
  timeZone: string;
  todayLocalDate: string;
  isClockedIn: boolean;
  openEntry: TimeEntry | null;
  todayWorkedSeconds: number;
  todayAutoClosedCount: number;
}
