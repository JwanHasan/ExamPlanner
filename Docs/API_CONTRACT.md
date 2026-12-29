# Exam Planner API Contract
 
**Version:** 1.1  
**Changes in 1.1:** exams implemented with extra fields (section 9), rooms and free rooms (section 31), campuses (section 32), adding and removing exam sessions (13.5 and 15.2), start and end times, group label and row version on sessions, optional fields on schedules and sessions, the three roles (5.3), a student's own exams (8.3) and the exam note on sessions (24.4). Nothing from 1.0 was renamed or removed.  
**Status:** Draft / team-review baseline  
**API base path:** `/api/v1`  
**Primary transport:** HTTPS  
**Default data format:** JSON (`application/json`)  
**Authentication:** JWT Bearer token  
**Backend:** C# / ASP.NET Core  
**Frontend:** JavaScript

---

## 1. Purpose

This document defines the contract between the Exam Planner frontend and backend.

It describes:

- which HTTP endpoints the frontend may call;
- which request fields the backend accepts;
- which response fields the backend returns;
- authentication and authorization expectations;
- standard error responses;
- file upload/download behavior;
- scheduling and conflict-checking operations.

The contract should be updated whenever the frontend/backend interface changes. Database implementation details are intentionally hidden behind the API.

---

## 2. Scope and source basis

Version 1 is based on the current project requirements, use cases, backlog, core-planning notes, diagrams, and product-owner/admin clarifications.

The contract currently covers:

1. Login.
2. Importing exam-planning data.
3. Reading classes, students, exams, and lecturers.
4. Creating/generating schedules.
5. Detecting student and examiner conflicts.
6. Rescheduling exams.
7. Assigning students to exams, including extra-time information.
8. Checking re-exam attempt eligibility.
9. Assigning examiners.
10. Managing lecturer constraints.
11. Approving a schedule.
12. Exporting an anonymized schedule.
13. Preserving schedule history/version information where supported.

The following project decisions are **not fully settled** and are therefore marked `TBD` where relevant:

- whether teachers/lecturers have their own authenticated accounts in Version 1;
- whether students ever log in;
- the exact meaning/scope of the “maximum 3 exams per week” rule;
- the email provider/protocol;
- room-planning endpoints;
- whether schedule generation/rebuilding is fully automatic in the first implementation;
- the exact accepted import file variants beyond the Excel source used by the current process.

---

## 3. General conventions

### 3.1 Base URL

All API endpoints use the relative base path:

```text
/api/v1
```

Example:

```text
POST /api/v1/auth/login
```

The host and port depend on the environment and are not part of this contract.

### 3.2 Authentication header

Protected endpoints require:

```http
Authorization: Bearer <access-token>
```

The login endpoint is public.

### 3.3 JSON naming

JSON fields use `camelCase`.

Example:

```json
{
  "examDate": "2027-01-18",
  "sessionType": "Ordinary"
}
```

### 3.4 Date and time formats

| Value | Format | Example |
|---|---|---|
| Date | `YYYY-MM-DD` | `2027-01-18` |
| Time | `HH:mm:ss` | `13:00:00` |
| Timestamp | ISO 8601 UTC | `2027-01-18T12:00:00Z` |

### 3.5 IDs

Internal resource IDs are integers unless the implementation later requires another representation.

Examples:

```text
studentId = 15
examId = 42
scheduleId = 7
```

The student's VIA ID is **not** the same as the internal `studentId`.

### 3.6 Boolean values

Boolean values are JSON `true` or `false`.

### 3.7 Standard success status codes

| Status | Meaning |
|---|---|
| `200 OK` | Request completed successfully |
| `201 Created` | A resource was created |
| `204 No Content` | Request succeeded and no response body is needed |

### 3.8 Standard error status codes

| Status | Meaning |
|---|---|
| `400 Bad Request` | Invalid request format or invalid field value |
| `401 Unauthorized` | Missing/invalid login credentials or JWT |
| `403 Forbidden` | Authenticated user lacks permission |
| `404 Not Found` | Requested resource does not exist |
| `409 Conflict` | Request violates a scheduling/business rule |
| `415 Unsupported Media Type` | Unsupported upload file type |
| `422 Unprocessable Content` | Request/file is readable but its data is invalid |
| `500 Internal Server Error` | Unexpected backend failure |

---

## 4. Standard error response

All JSON error responses should use the same structure.

```json
{
  "code": "STUDENT_OVERLAP",
  "message": "The selected date creates a student exam conflict.",
  "details": {}
}
```

### Fields

| Field | Type | Required | Meaning |
|---|---|---:|---|
| `code` | string | Yes | Machine-readable error code |
| `message` | string | Yes | Human-readable explanation |
| `details` | object | No | Additional structured information |

The frontend should make decisions using `code`, not by parsing the text in `message`.

---

# 5. Authentication

## 5.1 Login

### `POST /api/v1/auth/login`

Authenticates a user with VIA email/password credentials and returns a JWT access token.

**Authentication required:** No

### Request body

```json
{
  "email": "admin@via.dk",
  "password": "example-password"
}
```

| Field | Type | Required | Meaning |
|---|---|---:|---|
| `email` | string | Yes | VIA email address |
| `password` | string | Yes | Password supplied for authentication |

### `200 OK`

```json
{
  "accessToken": "<jwt-token>",
  "expiresAt": "2026-09-14T16:00:00Z",
  "user": {
    "id": 1,
    "email": "admin@via.dk",
    "role": "Admin"
  }
}
```

### Errors

| Status | Code | Meaning |
|---|---|---|
| `400` | `INVALID_LOGIN_REQUEST` | Email/password format is invalid |
| `401` | `INVALID_CREDENTIALS` | Email/password is incorrect |

### Notes

- Passwords must not be returned by the API.
- If the project stores credentials locally, passwords must not be stored as plain text.
- Current use-case documentation explicitly requires Admin login.
- Teachers and students log in the same way. What each role may do is in 5.3.

---

## 5.2 Current user

### `GET /api/v1/auth/me`

Returns the authenticated user's basic identity/role so the frontend can restore the session after a page reload.

**Authentication required:** Yes

### `200 OK`

```json
{
  "id": 1,
  "email": "admin@via.dk",
  "role": "Admin"
}
```

### Errors

| Status | Code |
|---|---|
| `401` | `UNAUTHORIZED` |

---

## 5.3 Roles (since 1.1)

The login token carries one role: `Admin` (the exam planner), `Teacher` or `Student`. Every endpoint checks it; a logged-in user without the right role gets `403 FORBIDDEN`.

What each role can do with exams:

| | Admin | Teacher | Student |
|---|---|---|---|
| See the exam plans and every exam in them: `GET /schedules`, `GET /schedules/current`, `GET /schedules/{id}`, `GET /exams` | yes | yes | no |
| Create a plan, and add, move, change or remove exams: `POST /schedules`, `POST /schedules/{id}/sessions`, `PATCH` and `DELETE /schedules/{id}/sessions/{sessionId}` | yes | no | no |
| Write or delete the note on an exam: `PUT` and `DELETE /planning-elements/{id}/note` | yes | yes | no |
| See their own exams: `GET /students/me/exams` (8.3) | no | no | yes |

The note is how teachers comment on an exam. There is one note per exam, shared by everyone who can see it, and it is shown on every session of that exam (24.4). Students never see notes.

Outside exams: the Admin can do everything; a Teacher can read the imported data (courses, planning elements, students, rooms, campuses) but not change it; a Student can only read their own information (`GET /students/me` and 8.3).

---

# 6. Importing data

## 6.1 Import planning data

### `POST /api/v1/imports`

Uploads an exam-planning file for validation and import.

**Authentication required:** Yes  
**Required role:** Admin  
**Content-Type:** `multipart/form-data`

### Form data

```text
file = exam-planning.xlsx
```

### `200 OK`

```json
{
  "importId": 12,
  "success": true,
  "classesImported": 223,
  "studentsImported": 814,
  "examsImported": 223,
  "warnings": [
    "2 rows contained missing lecturer information."
  ]
}
```

### Errors

| Status | Code | Meaning |
|---|---|---|
| `400` | `FILE_REQUIRED` | No file supplied |
| `415` | `UNSUPPORTED_FILE_TYPE` | File format is not supported |
| `422` | `INVALID_IMPORT_DATA` | File can be read but data is invalid/incomplete |
| `500` | `IMPORT_FAILED` | Import failed unexpectedly |

### Notes

- The frontend does not interact directly with the upload database or planning database.
- The current process is based on Excel exports. Additional accepted formats are `TBD`.
- Old classes must remain importable/available when students still require re-exams.

---

# 7. Classes

## 7.1 Get all classes

### `GET /api/v1/classes`

Returns classes available to the planning system, including older classes that remain relevant for re-exams.

**Authentication required:** Yes

### Optional query parameters

| Parameter | Type | Meaning |
|---|---|---|
| `courseId` | integer | Filter by course |
| `semester` | string | Filter by semester |
| `prefix` | string | Filter by programme prefix |
| `includeEnded` | boolean | Include classes past their teaching end date |

### `200 OK`

```json
[
  {
    "id": 18,
    "courseId": 4,
    "classCode": "IT-BPR2-A25",
    "nickname": "BPR2",
    "prefix": "IT",
    "semester": "7",
    "startDate": "2025-08-18",
    "endDate": "2026-01-30",
    "courseOffering": "Software Technology Engineering - Horsens"
  }
]
```

---

## 7.2 Get one class

### `GET /api/v1/classes/{classId}`

**Authentication required:** Yes

### `200 OK`

Returns one class object in the same format as above.

### Errors

| Status | Code |
|---|---|
| `404` | `CLASS_NOT_FOUND` |

---

# 8. Students

Student names and VIA IDs are privacy-sensitive data. They must never appear in the anonymized export.

## 8.1 Get students

### `GET /api/v1/students`

**Authentication required:** Yes  
**Recommended permission:** Admin/planning access

### Optional query parameters

| Parameter | Type | Meaning |
|---|---|---|
| `classId` | integer | Students enrolled in a class |
| `examId` | integer | Students assigned to an exam |

### `200 OK`

```json
[
  {
    "id": 15,
    "viaId": "123456",
    "name": "Example Student"
  }
]
```

---

## 8.2 Get one student

### `GET /api/v1/students/{studentId}`

**Authentication required:** Yes

### `200 OK`

```json
{
  "id": 15,
  "viaId": "123456",
  "name": "Example Student"
}
```

### Errors

| Status | Code |
|---|---|
| `404` | `STUDENT_NOT_FOUND` |

---

## 8.3 Get my exams (since 1.1)

### `GET /api/v1/students/me/exams`

The logged-in student's own exams, read-only. It takes no id, so a student can never ask for somebody else's exams.

**Authentication required:** Yes  
**Required role:** Student

### `200 OK`

```json
[
  {
    "sessionId": 31,
    "scheduleId": 7,
    "planName": "January 2027 Exam Plan",
    "planApproved": false,
    "examDate": "2027-01-14",
    "startTime": "09:00:00",
    "endTime": "12:00:00",
    "groupLabel": "Group A",
    "planningElementId": "6f1c2a8e-0d4b-4b5e-9a57-2c6b1f0e9d11",
    "nickname": "IT-ADS1-A25",
    "courseCode": "ADS1",
    "courseName": "Algoritmer og datastrukturer",
    "roomName": "C05.16",
    "campus": "Horsens"
  }
]
```

### Notes

- Only exams of planning elements the student is enrolled in (from the Opslagsark import).
- For each month only the newest exam plan counts: the same plan the calendar shows for that month. `planApproved` is `false` while that plan is a draft, so dates can still change.
- `startTime`, `endTime` and `roomName` are `null` when they have not been decided yet.
- Teacher notes are left out.
- Sorted by date, then start time.

### Errors

| Status | Code | Meaning |
|---|---|---|
| `401` | `UNAUTHORIZED` | Not logged in |
| `403` | `FORBIDDEN` | The user is not a student |
| `404` | `STUDENT_NOT_FOUND` | The account has no student record |

---

# 9. Exams

## 9.1 Get exams

### `GET /api/v1/exams`

Returns exams available for planning.

**Authentication required:** Yes

### Optional query parameters

| Parameter | Type | Meaning |
|---|---|---|
| `classId` | integer | Exams linked to a class |
| `priority` | integer | Filter by priority |
| `city` | string | Filter by city/campus |

### `200 OK`

```json
[
  {
    "id": 42,
    "gradingScale": "7-point scale",
    "examinerType": "External",
    "examFormat": "Oral",
    "prerequisites": "Project submitted",
    "duration": "20 min. per student",
    "planningResponsible": "ABC",
    "city": "Horsens",
    "remarks": "",
    "priority": 3,
    "classes": [
      {
        "id": 18,
        "classCode": "IT-BPR2-A25"
      }
    ]
  }
]
```

### Current implementation (1.1)

The list has one entry for every imported planning element (`Planlægningselement`): everything that can be planned. The exam itself is an `AssessmentEvent`, which the import does not make; a planning element gets its exam the first time it is planned (13.5). Until then `id` is `null`, and 9.2 cannot find it yet. Since 1.1 every entry also has these fields:

```json
{
  "planningElementId": "6f1c2a8e-0d4b-4b5e-9a57-2c6b1f0e9d11",
  "nickname": "IT-ADS1-A25",
  "name": "Algoritmer og datastrukturer",
  "courseId": 5,
  "courseCode": "ADS1",
  "courseName": "Algoritmer og datastrukturer",
  "campusId": 2,
  "startDate": "2026-09-01",
  "endDate": "2027-01-31"
}
```

- `planningElementId` is what 13.5 and 15.1 use to plan the exam.
- `nickname` is the planning element's Kaldenavn, and `classes` are the classes with that class code.
- `city` is the name of the planning element's campus, and `city` in the query matches it without regard to case.
- `examFormat` lists the forms ticked in the planning element (`Written`, `Oral`, `Written and oral`, `Project`, `Practical`).
- `priority` is the course's priority tier and `remarks` is the exam's note (empty until the exam exists).
- `prerequisites`, `duration` and `planningResponsible` are empty strings, because the database does not store them yet.

Sorted by `nickname`.

---

## 9.2 Get one exam

### `GET /api/v1/exams/{examId}`

**Authentication required:** Yes

### `200 OK`

Returns one exam object in the same format as above.

### Errors

| Status | Code |
|---|---|
| `404` | `EXAM_NOT_FOUND` |

---

# 10. Student exam assignment and re-exam eligibility

A student's assignment to an exam is separate from the student's class enrollment and from exam hand-in deadlines.

The backend is responsible for checking whether the student still has an available exam attempt.

## 10.1 Get student eligibility for an exam

### `GET /api/v1/exams/{examId}/students/{studentId}/eligibility`

Checks whether a student may currently be assigned to the exam/re-exam.

**Authentication required:** Yes  
**Required role:** Admin

### `200 OK`

```json
{
  "studentId": 15,
  "examId": 42,
  "eligible": true,
  "attemptsUsed": 2,
  "maxAttempts": 3,
  "remainingAttempts": 1,
  "reason": null
}
```

Example when no attempt remains:

```json
{
  "studentId": 15,
  "examId": 42,
  "eligible": false,
  "attemptsUsed": 3,
  "maxAttempts": 3,
  "remainingAttempts": 0,
  "reason": "NO_REMAINING_ATTEMPTS"
}
```

### Business-rule note

- A student normally has three attempts.
- An approved additional attempt may raise the permitted maximum (for example to four).
- An accepted illness absence does not consume an attempt.
- The API stores/returns the resulting attempt state; it does not need to store medical details unless the project scope is later expanded.

---

## 10.2 Assign student to exam

### `PUT /api/v1/exams/{examId}/students/{studentId}`

Assigns a student to an exam and stores whether that student requires extra time for that exam.

**Authentication required:** Yes  
**Required role:** Admin

### Request body

```json
{
  "extraTime": true
}
```

### `200 OK`

```json
{
  "studentId": 15,
  "examId": 42,
  "extraTime": true,
  "attemptsUsed": 2,
  "maxAttempts": 3,
  "remainingAttempts": 1,
  "eligible": true
}
```

### Errors

| Status | Code | Meaning |
|---|---|---|
| `404` | `STUDENT_NOT_FOUND` | Student does not exist |
| `404` | `EXAM_NOT_FOUND` | Exam does not exist |
| `409` | `NO_REMAINING_ATTEMPTS` | Student has used all permitted attempts |
| `409` | `PREREQUISITES_NOT_MET` | Student fails a required eligibility rule, if implemented |

---

## 10.3 Remove student from exam

### `DELETE /api/v1/exams/{examId}/students/{studentId}`

**Authentication required:** Yes  
**Required role:** Admin

### `204 No Content`

---

# 11. Lecturers and examiner assignments

## 11.1 Get lecturers

### `GET /api/v1/lecturers`

**Authentication required:** Yes

### `200 OK`

```json
[
  {
    "id": 8,
    "initials": "ABC"
  }
]
```

---

## 11.2 Get one lecturer

### `GET /api/v1/lecturers/{lecturerId}`

**Authentication required:** Yes

### `200 OK`

```json
{
  "id": 8,
  "initials": "ABC"
}
```

---

## 11.3 Assign examiner to exam

### `PUT /api/v1/exams/{examId}/examiners/{lecturerId}`

Assigns a lecturer/examiner to an exam.

**Authentication required:** Yes  
**Required role:** Admin

### Request body

```json
{
  "role": "InternalExaminer"
}
```

### `200 OK`

```json
{
  "examId": 42,
  "lecturerId": 8,
  "role": "InternalExaminer"
}
```

### Errors

| Status | Code |
|---|---|
| `404` | `EXAM_NOT_FOUND` |
| `404` | `LECTURER_NOT_FOUND` |

---

## 11.4 Remove examiner from exam

### `DELETE /api/v1/exams/{examId}/examiners/{lecturerId}`

**Authentication required:** Yes  
**Required role:** Admin

### `204 No Content`

---

# 12. Lecturer constraints

Lecturer constraints represent dates on which a lecturer is unavailable or has another planning preference.

## 12.1 Get lecturer constraints

### `GET /api/v1/lecturers/{lecturerId}/constraints`

**Authentication required:** Yes

### `200 OK`

```json
[
  {
    "id": 73,
    "constraintDate": "2027-01-14",
    "constraintType": "Unavailable",
    "note": "Unavailable this day"
  }
]
```

---

## 12.2 Create lecturer constraint

### `POST /api/v1/lecturers/{lecturerId}/constraints`

**Authentication required:** Yes

### Request body

```json
{
  "constraintDate": "2027-01-14",
  "constraintType": "Unavailable",
  "note": "Unavailable this day"
}
```

### `201 Created`

```json
{
  "id": 73,
  "lecturerId": 8,
  "constraintDate": "2027-01-14",
  "constraintType": "Unavailable",
  "note": "Unavailable this day"
}
```

### Notes

The exact allowed values for `constraintType` are still subject to team/PO agreement. A reasonable initial set is:

```text
Unavailable
Preferred
Required
```

The core-planning notes also distinguish must-respect and nice-to-have constraints. The final enum should be agreed before implementation.

---

## 12.3 Update lecturer constraint

### `PATCH /api/v1/lecturers/{lecturerId}/constraints/{constraintId}`

**Authentication required:** Yes

Example request:

```json
{
  "constraintType": "Preferred",
  "note": "Prefer another date if possible"
}
```

### `200 OK`

Returns the updated constraint.

---

## 12.4 Delete lecturer constraint

### `DELETE /api/v1/lecturers/{lecturerId}/constraints/{constraintId}`

**Authentication required:** Yes

### `204 No Content`

---

# 13. Schedule creation and generation

## 13.1 Create/generate schedule

### `POST /api/v1/schedules`

Creates a new exam schedule using the current imported planning data.

**Authentication required:** Yes  
**Required role:** Admin

### Request body

```json
{
  "name": "January 2027 Exam Plan",
  "examDays": [
    {
      "date": "2027-01-04",
      "type": "Ordinary",
      "usable": true
    },
    {
      "date": "2027-01-05",
      "type": "Ordinary",
      "usable": true
    },
    {
      "date": "2027-02-10",
      "type": "ReExam",
      "usable": true
    }
  ]
}
```

### `201 Created`

```json
{
  "id": 7,
  "name": "January 2027 Exam Plan",
  "approved": false,
  "version": 1,
  "sessions": [
    {
      "id": 31,
      "examId": 42,
      "examDate": "2027-01-14",
      "sessionType": "Ordinary",
      "locked": false,
      "note": ""
    }
  ],
  "unplacedExams": []
}
```

### Notes

The scheduling engine should take the project's core rules into account, including where implemented:

- student clashes;
- examiner/lecturer clashes;
- lecturer constraints;
- priority order;
- co-taught courses that must share a date;
- usable exam days;
- locked sessions;
- exam-day capacity rules;
- multi-day exams.

Not every rule needs to be implemented in the first sprint, but the frontend contract should not require direct access to the algorithm.

### Current implementation (1.1)

The backend does not place exams automatically yet. It creates the schedule with the given exam days and no sessions (`sessions` and `unplacedExams` are empty), and the planners add exams with 13.5. `type` defaults to `Ordinary` and `usable` to `true`, and a date may only be listed once.

### Errors

| Status | Code | Meaning |
|---|---|---|
| `400` | `INVALID_REQUEST` | No name, an exam day without a date, an unknown type or a date listed twice |
| `403` | `FORBIDDEN` | The user is not an Admin |

---

## 13.2 List schedules

### `GET /api/v1/schedules`

**Authentication required:** Yes

### `200 OK`

```json
[
  {
    "id": 7,
    "name": "January 2027 Exam Plan",
    "approved": false,
    "version": 1
  }
]
```

Since 1.1 every schedule also has `firstDay` and `lastDay`: its first and last exam day (`null` when it has none). The frontend uses them to find the schedule of a month. `version` is `1` until version history is stored.

---

## 13.3 Get current schedule

### `GET /api/v1/schedules/current`

Returns the schedule considered current by the system.

**Authentication required:** Yes

### `200 OK`

Returns a full schedule object.

### Errors

| Status | Code |
|---|---|
| `404` | `NO_CURRENT_SCHEDULE` |

The current schedule is the most recently created one.

---

## 13.4 Get schedule

### `GET /api/v1/schedules/{scheduleId}`

**Authentication required:** Yes

### `200 OK`

```json
{
  "id": 7,
  "name": "January 2027 Exam Plan",
  "approved": false,
  "version": 1,
  "sessions": [
    {
      "id": 31,
      "examId": 42,
      "examDate": "2027-01-14",
      "sessionType": "Ordinary",
      "locked": false,
      "note": ""
    }
  ],
  "unplacedExams": []
}
```

### Errors

| Status | Code |
|---|---|
| `404` | `SCHEDULE_NOT_FOUND` |

---

## 13.5 Add an exam session (since 1.1)

### `POST /api/v1/schedules/{scheduleId}/sessions`

Plans the exam of a planning element (section 9) on a day, at a time, in a room.

**Authentication required:** Yes  
**Required role:** Admin

### Request body

```json
{
  "planningElementId": "6f1c2a8e-0d4b-4b5e-9a57-2c6b1f0e9d11",
  "examDate": "2027-01-14",
  "startTime": "09:00:00",
  "endTime": "12:00:00",
  "roomId": 3,
  "groupLabel": "Group A"
}
```

`groupLabel` is optional; the other fields are required.

### `201 Created`

```json
{
  "id": 31,
  "examId": 42,
  "planningElementId": "6f1c2a8e-0d4b-4b5e-9a57-2c6b1f0e9d11",
  "examDate": "2027-01-14",
  "sessionType": "Ordinary",
  "locked": false,
  "note": "",
  "startTime": "09:00:00",
  "endTime": "12:00:00",
  "groupLabel": "Group A",
  "rowVersion": "9b2f4c0e7a1d4e33b8c5f6a7d8e9f012",
  "nickname": "IT-ADS1-A25",
  "courseId": 5,
  "courseCode": "ADS1",
  "courseName": "Algoritmer og datastrukturer",
  "roomId": 3,
  "roomName": "C05.16",
  "campusId": 2,
  "campus": "Horsens"
}
```

### Notes

- If the planning element has no exam yet, the backend makes it (an `AssessmentEvent` with one required exam day). Every later session of the element uses the same `examId`.
- Times use the `HH:mm:ss` format (3.4), and `endTime` must be after `startTime`.
- The date must be a weekday and one of the schedule's usable exam days.
- A day can have several sessions, and an exam can have several sessions (for example one per group).
- The session takes place at the campus of its room (`campusId` and `campus`).
- A room can be given to two sessions at the same time; the frontend warns about it, but the backend does not refuse it (conflict checks, section 14, are not implemented yet).
- `rowVersion` changes every time the session is saved. Send it back with 15.1.
- Sessions are sorted by date, then start time.

### Errors

| Status | Code | Meaning |
|---|---|---|
| `400` | `INVALID_REQUEST` | A required field is missing, or the exam does not end after it starts |
| `403` | `FORBIDDEN` | The user is not an Admin |
| `404` | `SCHEDULE_NOT_FOUND` | The schedule does not exist |
| `404` | `PLANNING_ELEMENT_NOT_FOUND` | The planning element does not exist |
| `404` | `ROOM_NOT_FOUND` | The room does not exist |
| `409` | `SCHEDULE_APPROVED` | The schedule is approved and can no longer be changed |
| `422` | `NOT_AN_EXAM_DAY` | The date is a weekend or not an exam day of this schedule |

---

# 14. Conflict checking

## 14.1 Scan schedule for conflicts

### `GET /api/v1/schedules/{scheduleId}/conflicts`

Checks the schedule for conflicts without changing it.

**Authentication required:** Yes

### `200 OK`

```json
{
  "hasConflicts": true,
  "conflicts": [
    {
      "type": "STUDENT_OVERLAP",
      "date": "2027-01-14",
      "examIds": [42, 67],
      "affectedStudentIds": [15, 91],
      "affectedCount": 2
    },
    {
      "type": "EXAMINER_OVERLAP",
      "date": "2027-01-16",
      "examIds": [31, 44],
      "lecturerIds": [8],
      "affectedCount": 1
    }
  ]
}
```

### Initial conflict codes

```text
STUDENT_OVERLAP
EXAMINER_OVERLAP
LECTURER_UNAVAILABLE
CAMPUS_CONFLICT
WEEKLY_EXAM_LIMIT
```

`WEEKLY_EXAM_LIMIT` is included because it appears in the approval use case, but its exact scope (for example per student vs. another interpretation) is `TBD` and must be clarified before enforcing it.

---

# 15. Rescheduling exam sessions

## 15.1 Move an exam session

### `PATCH /api/v1/schedules/{scheduleId}/sessions/{sessionId}`

Changes an existing exam session, most commonly its date.

**Authentication required:** Yes  
**Required role:** Admin

### Request body

```json
{
  "examDate": "2027-01-18"
}
```

Since 1.1 the body may also contain `planningElementId`, `startTime`, `endTime`, `roomId`, `groupLabel` and `rowVersion`. Send only the fields that change, plus `rowVersion`; at least one field other than `rowVersion` is required. The response contains the same session fields as 13.5.

`rowVersion` is the value from the last time the session was read. When it is sent and someone else has saved the session since, nothing is changed and the answer is `409 SESSION_CHANGED`; reload the schedule and try again. Without `rowVersion` the change is always saved.

### `200 OK`

```json
{
  "id": 31,
  "examId": 42,
  "examDate": "2027-01-18",
  "sessionType": "Ordinary",
  "locked": false,
  "note": ""
}
```

### Conflict response: `409 Conflict`

```json
{
  "code": "STUDENT_OVERLAP",
  "message": "The selected date creates a student exam conflict.",
  "details": {
    "conflictingExamIds": [67],
    "affectedCount": 3
  }
}
```

### Notification side effect

If automatic schedule-update emails are enabled, a successful schedule modification may trigger the backend notification mechanism. The frontend does not need to call an email endpoint directly.

### Errors (since 1.1)

| Status | Code | Meaning |
|---|---|---|
| `400` | `INVALID_REQUEST` | Nothing to change, or the exam does not end after it starts |
| `403` | `FORBIDDEN` | The user is not an Admin |
| `404` | `SCHEDULE_NOT_FOUND`, `SESSION_NOT_FOUND`, `PLANNING_ELEMENT_NOT_FOUND`, `ROOM_NOT_FOUND` | Something referred to does not exist |
| `409` | `SCHEDULE_APPROVED` | The schedule is approved and can no longer be changed |
| `409` | `SESSION_CHANGED` | Someone else saved the session after `rowVersion` was read |
| `422` | `NOT_AN_EXAM_DAY` | As in 13.5 |

Conflict checks (`STUDENT_OVERLAP` and similar) are not implemented yet.

---

## 15.2 Remove an exam session (since 1.1)

### `DELETE /api/v1/schedules/{scheduleId}/sessions/{sessionId}`

**Authentication required:** Yes  
**Required role:** Admin

### `204 No Content`

The exam itself (`examId`) is kept, so it can be planned again.

### Errors

| Status | Code |
|---|---|
| `403` | `FORBIDDEN` |
| `404` | `SCHEDULE_NOT_FOUND` |
| `404` | `SESSION_NOT_FOUND` |
| `409` | `SCHEDULE_APPROVED` |

---

# 16. Locking exam sessions

The core-planning notes refer to exams whose date is already decided and must not be moved automatically.

## 16.1 Change lock state

### `PATCH /api/v1/schedules/{scheduleId}/sessions/{sessionId}/lock`

**Authentication required:** Yes  
**Required role:** Admin

### Request body

```json
{
  "locked": true
}
```

### `200 OK`

```json
{
  "sessionId": 31,
  "locked": true
}
```

This endpoint may be deferred if lock/unlock is not part of the first frontend implementation.

---

# 17. Rebuilding a schedule after changes

The core-planning notes specify that late constraints should allow affected exams to be replanned while preserving already approved/locked work.

## 17.1 Rebuild affected schedule

### `POST /api/v1/schedules/{scheduleId}/rebuild`

**Authentication required:** Yes  
**Required role:** Admin

### Request body

```json
{
  "affectedExamIds": [42, 67]
}
```

If `affectedExamIds` is omitted, the backend may determine the affected set itself.

### `200 OK`

```json
{
  "scheduleId": 7,
  "previousVersion": 1,
  "newVersion": 2,
  "movedSessions": [31],
  "unplacedExams": []
}
```

This endpoint is part of the planned core logic and may be deferred until schedule regeneration is implemented.

---

# 18. Schedule approval

## 18.1 Approve schedule

### `POST /api/v1/schedules/{scheduleId}/approve`

Approves a schedule after the required checks have been performed.

**Authentication required:** Yes

**Authorization:** Requires schedule-approval permission. The use-case actor is currently called `Teacher`; exact authentication/role mapping is `TBD`.

### Request body

Nobody is required initially.

### `200 OK`

```json
{
  "id": 7,
  "approved": true,
  "approvedAt": "2027-01-02T12:00:00Z"
}
```

### Errors

| Status | Code | Meaning |
|---|---|---|
| `404` | `SCHEDULE_NOT_FOUND` | Schedule does not exist |
| `409` | `SCHEDULE_HAS_CONFLICTS` | Blocking conflicts remain |

Example conflict response:

```json
{
  "code": "SCHEDULE_HAS_CONFLICTS",
  "message": "The schedule cannot be approved while blocking conflicts remain.",
  "details": {
    "conflictCount": 3
  }
}
```

---

# 19. Schedule history and versions

Project/core-logic notes state that previous plans should be preserved when a plan is rebuilt.

## 19.1 Get schedule versions

### `GET /api/v1/schedules/{scheduleId}/versions`

**Authentication required:** Yes

### `200 OK`

```json
[
  {
    "version": 1,
    "createdAt": "2027-01-02T09:00:00Z"
  },
  {
    "version": 2,
    "createdAt": "2027-01-03T10:15:00Z"
  }
]
```

---

## 19.2 Get a specific version

### `GET /api/v1/schedules/{scheduleId}/versions/{version}`

**Authentication required:** Yes

Returns a read-only snapshot of that schedule version.

This version-history API may be deferred if history storage is not part of the first implementation sprint.

---

# 20. Exporting an anonymized schedule

## 20.1 Export schedule

### `GET /api/v1/schedules/{scheduleId}/export?format=xlsx`

Exports a schedule in the layout of the planners' cross sheet ("Krydsark"), without anything that points to a person.
`format` may be left out; `xlsx` is the only format.

**Authentication required:** Yes  
**Required role:** Admin

### Successful response

```http
200 OK
Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet
Content-Disposition: attachment; filename="Krydsark - Eksamensplan V25 (anonymiseret).xlsx"
```

The response body is the generated file: one row per exam, a column per exam day, and a column per re-exam day.

- The sheet covers an exam season. January is exported together with the newest February plan, and June with the
  newest August plan. Exporting either of the two gives the same sheet.
- Exams whose period ends in the season but that have no date yet are listed as "Ikke planlagt".
- A cell is left empty (and is coloured blue) when the system does not have the information.

### Errors

| Status | Code | Meaning |
|---|---|---|
| `400` | `INVALID_REQUEST` | Unknown format, or the schedule has no exam days |
| `404` | `SCHEDULE_NOT_FOUND` | No such schedule |
| `409` | `ANONYMIZATION_FAILED` | File must not be downloaded if anonymization fails |
| `500` | `EXPORT_FAILED` | Export generation failed |

### Privacy rule

Student `name` and `viaId` must not be included in the exported external schedule.
Students are only counted. Teachers are shown with their initials (or as `U01`, `U02`, ... when those are not known), and notes and group labels, which are
free text, are not copied. The finished file is checked for known names, emails and student ids before it is returned.

Anonymization must be performed by the backend before the file is returned. The frontend must not receive sensitive data and merely hide it visually.

---

# 21. Automatic email notifications

The project requirement states that the system automatically sends an email when the exam plan is updated.

This is primarily a backend side effect and therefore does **not** require a public frontend endpoint in Version 1.

Examples of operations that may trigger notifications:

- successful exam rescheduling;
- schedule rebuild;
- schedule approval;
- other PO-approved schedule changes.

The exact email provider/protocol and recipient rules are `TBD`.

If manual resend functionality is requested later, it should be added as a separate endpoint instead of exposing the internal email service directly.

---

# 22. Hand-in data

The current diagrams model exam hand-ins separately because an exam can have multiple deadlines/parts.

The current frontend requirements do not explicitly require CRUD screens for hand-ins, so no mandatory Version 1 write endpoints are defined here.

If the frontend needs this data, the following read endpoint is recommended:

### `GET /api/v1/exams/{examId}/hand-ins`

Example response:

```json
[
  {
    "id": 91,
    "handInDate": "2026-12-19",
    "handInTime": "13:00:00",
    "part": "Part 1",
    "note": ""
  }
]
```

Write endpoints can be added when a requirement explicitly asks users to create/edit hand-in deadlines.

---

# 23. Frontend service/function contract

The frontend may wrap the HTTP endpoints in functions similar to the following TypeScript-style signatures.

These are examples of frontend-facing function signatures; they do not force a specific JavaScript framework.

```ts
login(
  email: string,
  password: string
): Promise<LoginResponse>

getCurrentUser(): Promise<AuthUser>

importData(
  file: File
): Promise<ImportResult>

getClasses(): Promise<CourseClass[]>

getStudents(): Promise<Student[]>

getExams(): Promise<Exam[]>

getLecturers(): Promise<Lecturer[]>

getExamEligibility(
  examId: number,
  studentId: number
): Promise<ExamEligibility>

assignStudent(
  examId: number,
  studentId: number,
  extraTime: boolean
): Promise<StudentExamAssignment>

removeStudentFromExam(
  examId: number,
  studentId: number
): Promise<void>

assignExaminer(
  examId: number,
  lecturerId: number,
  role: string
): Promise<ExaminerAssignment>

removeExaminer(
  examId: number,
  lecturerId: number
): Promise<void>

getLecturerConstraints(
  lecturerId: number
): Promise<LecturerConstraint[]>

createLecturerConstraint(
  lecturerId: number,
  request: CreateLecturerConstraintRequest
): Promise<LecturerConstraint>

createSchedule(
  request: CreateScheduleRequest
): Promise<Schedule>

getSchedules(): Promise<ScheduleSummary[]>

getCurrentSchedule(): Promise<Schedule>

getSchedule(
  scheduleId: number
): Promise<Schedule>

scanConflicts(
  scheduleId: number
): Promise<ConflictResult>

rescheduleExam(
  scheduleId: number,
  sessionId: number,
  newDate: string
): Promise<ExamSession>

setSessionLocked(
  scheduleId: number,
  sessionId: number,
  locked: boolean
): Promise<SessionLockResult>

rebuildSchedule(
  scheduleId: number,
  affectedExamIds?: number[]
): Promise<ScheduleRebuildResult>

approveSchedule(
  scheduleId: number
): Promise<ScheduleApprovalResult>

exportSchedule(
  scheduleId: number
): Promise<Blob>
```

---

# 24. Suggested DTO shapes

These are shared shapes that frontend and backend should agree on. They may be implemented with C# DTO classes on the backend and JavaScript/TypeScript types on the frontend.

## 24.1 `AuthUser`

```json
{
  "id": 1,
  "email": "admin@via.dk",
  "role": "Admin"
}
```

## 24.2 `Student`

```json
{
  "id": 15,
  "viaId": "123456",
  "name": "Example Student"
}
```

## 24.3 `CourseClass`

```json
{
  "id": 18,
  "courseId": 4,
  "classCode": "IT-BPR2-A25",
  "nickname": "BPR2",
  "prefix": "IT",
  "semester": "7",
  "startDate": "2025-08-18",
  "endDate": "2026-01-30",
  "courseOffering": "Software Technology Engineering - Horsens"
}
```

## 24.4 `ExamSession`

```json
{
  "id": 31,
  "examId": 42,
  "examDate": "2027-01-18",
  "sessionType": "Ordinary",
  "locked": false,
  "note": ""
}
```

Since 1.1 a session also contains `planningElementId`, `startTime`, `endTime`, `groupLabel`, `rowVersion`, `nickname`, `courseId`, `courseCode`, `courseName`, `roomId`, `roomName`, `campusId` and `campus` (see 13.5), and `teachers`, the exam's teachers as a list of `{ "id", "name" }`.

`note` is the teacher note on the exam, the text written with `PUT /planning-elements/{id}/note` (5.3). It belongs to the exam, so every session of the same exam shows the same note; it is `""` when there is none.

## 24.5 `StudentExamAssignment`

```json
{
  "studentId": 15,
  "examId": 42,
  "extraTime": true,
  "attemptsUsed": 2,
  "maxAttempts": 3,
  "remainingAttempts": 1,
  "eligible": true
}
```

## 24.6 `ExaminerAssignment`

```json
{
  "examId": 42,
  "lecturerId": 8,
  "role": "InternalExaminer"
}
```

## 24.7 `ScheduleSummary`

```json
{
  "id": 7,
  "name": "January 2027 Exam Plan",
  "approved": false,
  "version": 1
}
```

Since 1.1 also `firstDay` and `lastDay` (dates or `null`, see 13.2).

## 24.8 `Conflict`

```json
{
  "type": "STUDENT_OVERLAP",
  "date": "2027-01-14",
  "examIds": [42, 67],
  "affectedCount": 2
}
```

## 24.9 `Room` (since 1.1)

```json
{
  "id": 3,
  "name": "C05.16",
  "capacity": 40,
  "campusId": 2,
  "campus": "Horsens"
}
```

## 24.10 `Campus` (since 1.1)

```json
{
  "id": 2,
  "name": "Horsens",
  "isVirtual": false
}
```

---

# 25. Privacy and security rules

1. Passwords must never be returned by the API.
2. Sensitive student identity data (`name`, `viaId`) must be protected by authorization.
3. The anonymized export must not contain student names or VIA IDs.
4. Protected endpoints require a valid JWT.
5. The frontend must not connect directly to PostgreSQL.
6. Database connection strings, signing keys, passwords, and other secrets must not be returned through API responses.
7. Detailed medical documentation is outside the current API contract; attempt eligibility stores the academic result of such decisions, not medical details.

---

# 26. Internal architecture that is not part of the API contract

The project currently considers two PostgreSQL databases: one for uploaded/raw data and one for working/application data.

This is a backend implementation detail. The frontend should not know which database stores a resource and should not receive database-specific information.

The API remains the same if the backend later changes from two databases to one, provided the response/request contract is unchanged.

---

# 27. Explicitly deferred / TBD areas

The following should not be silently invented during implementation. The team/PO should decide them first.

| Topic | Current status |
|---|---|
| Teacher login/authentication | Use cases/backlog reference Teacher access, but exact login model is not final |
| Student login | Project notes mention possible viewing, but current formal login use case is Admin-focused |
| Weekly maximum of 3 exams | Rule exists in approval use case; exact scope needs clarification |
| Room planning | Since 1.1 rooms can be added and chosen per exam session (section 31), with a start and end time. Capacity checks and room clashes are not specified yet |
| Teacher messaging | Backlog mentions send/receive/flags; exact workflow/endpoints need clarification |
| Email provider | Requirement exists; provider/protocol not selected |
| Constraint enum values | Must-respect vs nice-to-have terminology needs final agreement |
| Accepted import formats | Excel is current source; additional formats are not finalized |
| Full schedule rebuild/version UI | Core logic describes it; may be implemented after MVP |
| WAYF/external VIA identity integration | Mentioned as a future question, not a current decision |

---

# 28. Minimum Version 1 endpoint checklist

The following endpoints are the minimum recommended baseline for frontend/backend integration.

| Method | Endpoint | Purpose |
|---|---|---|
| `POST` | `/api/v1/auth/login` | Login |
| `GET` | `/api/v1/auth/me` | Restore logged-in user |
| `POST` | `/api/v1/imports` | Import planning data |
| `GET` | `/api/v1/classes` | List classes |
| `GET` | `/api/v1/students` | List students |
| `GET` | `/api/v1/exams` | List exams |
| `GET` | `/api/v1/lecturers` | List lecturers/examiners |
| `GET` | `/api/v1/exams/{examId}/students/{studentId}/eligibility` | Check exam-attempt eligibility |
| `PUT` | `/api/v1/exams/{examId}/students/{studentId}` | Assign student / extra time |
| `PUT` | `/api/v1/exams/{examId}/examiners/{lecturerId}` | Assign examiner |
| `GET` | `/api/v1/lecturers/{lecturerId}/constraints` | Read constraints |
| `POST` | `/api/v1/lecturers/{lecturerId}/constraints` | Add constraint |
| `POST` | `/api/v1/schedules` | Create/generate schedule |
| `GET` | `/api/v1/schedules/current` | Open current schedule |
| `GET` | `/api/v1/schedules/{scheduleId}` | Read schedule |
| `GET` | `/api/v1/schedules/{scheduleId}/conflicts` | Scan for conflicts |
| `PATCH` | `/api/v1/schedules/{scheduleId}/sessions/{sessionId}` | Reschedule exam |
| `POST` | `/api/v1/schedules/{scheduleId}/approve` | Approve schedule |
| `GET` | `/api/v1/schedules/{scheduleId}/export?format=xlsx` | Export anonymized schedule |

The lock, rebuild, and version-history endpoints are recommended but may be implemented after the first integration milestone.

---

# 29. Contract change rules

To prevent frontend/backend mismatches:

1. Update this file before or together with a contract-changing code change.
2. Do not rename JSON fields without coordinating with both frontend and backend developers.
3. Do not change endpoint URLs or HTTP methods silently.
4. Add new optional response fields freely when they do not break existing clients.
5. A breaking API change should be explicitly discussed and may require a new API version.
6. Prefer machine-readable error codes over frontend parsing of error messages.
7. Pull requests that change the API should identify the affected endpoint(s) in the PR description.

---

# 30. Example end-to-end flow

A typical administrator workflow using this contract is:

```text
1. POST /auth/login
2. POST /imports
3. GET /classes, /students, /exams, /lecturers
4. POST /schedules
5. GET /schedules/{id}/conflicts
6. PATCH /schedules/{id}/sessions/{sessionId} when an exam must move
7. PUT /exams/{examId}/students/{studentId} when assigning a student
8. PUT /exams/{examId}/examiners/{lecturerId} when assigning an examiner
9. GET /schedules/{id}/conflicts again
10. POST /schedules/{id}/approve
11. GET /schedules/{id}/export?format=xlsx
```

Automatic email notifications are handled by the backend when the configured schedule-update events occur.

---

# 31. Rooms (since 1.1)

## 31.1 Get rooms

### `GET /api/v1/rooms`

**Authentication required:** Yes

### `200 OK`

```json
[
  {
    "id": 3,
    "name": "C05.16",
    "capacity": 40,
    "campusId": 2,
    "campus": "Horsens"
  }
]
```

Sorted by campus, then name. `campus` is the name of the campus (section 32).

---

## 31.2 Add a room

### `POST /api/v1/rooms`

**Authentication required:** Yes  
**Required role:** Admin

### Request body

```json
{
  "name": "C05.16",
  "capacity": 40,
  "campusId": 2
}
```

All fields are required; `capacity` is at least 1, and `campusId` is a campus from 32.1.

### `201 Created`

Returns the new `Room` (24.9).

### Errors

| Status | Code | Meaning |
|---|---|---|
| `400` | `INVALID_REQUEST` | A field is missing, or the capacity is below 1 |
| `403` | `FORBIDDEN` | The user is not an Admin |
| `404` | `CAMPUS_NOT_FOUND` | The campus does not exist |
| `409` | `ROOM_EXISTS` | A room with the same name already exists at that campus |

---

## 31.3 Get free rooms

### `GET /api/v1/rooms/available`

The rooms for the "Find available rooms" page.

**Authentication required:** Yes

### Optional query parameters

| Parameter | Type | Meaning |
|---|---|---|
| `date` | date | Leaves out every room that has an exam session on that day (in any schedule) |
| `campus` | string | Only rooms at this campus (its name, without regard to case) |
| `search` | string | Room name or campus name contains this text |

### `200 OK`

```json
[
  {
    "id": 3,
    "name": "C05.16",
    "campus": "Horsens",
    "capacity": 40
  }
]
```

Sorted by campus, then name. Without `date` every room is listed.

---

# 32. Campuses (since 1.1)

## 32.1 Get campuses

### `GET /api/v1/campuses`

**Authentication required:** Yes

### `200 OK`

```json
[
  {
    "id": 2,
    "name": "Horsens",
    "isVirtual": false
  }
]
```

Sorted by name. The import makes the campuses from the end of `Aktivitetsudbud` (for example `..., Campus Horsens`), so there are none before the first import. `isVirtual` is always `false` for now; an online offering (`Campus Horsens (online)`) belongs to the campus `Horsens`.

---

## End of API Contract Version 1.1