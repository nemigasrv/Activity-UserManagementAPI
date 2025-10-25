#!/bin/bash

# User Management API Test Script
# Make sure the API is running before executing this script
# Run: dotnet run --project Activity-UserManagementAPI/Activity-UserManagementAPI.csproj

BASE_URL="http://localhost:5208"

echo "=========================================="
echo "User Management API Tests"
echo "=========================================="
echo ""

# Test 1: GET all users
echo "1. GET all users"
curl -X GET "$BASE_URL/users" -H "Accept: application/json"
echo -e "\n\n"

# Test 2: GET user by ID (User 1)
echo "2. GET user by ID (User 1)"
curl -X GET "$BASE_URL/users/1" -H "Accept: application/json"
echo -e "\n\n"

# Test 3: GET user by ID (User 2)
echo "3. GET user by ID (User 2)"
curl -X GET "$BASE_URL/users/2" -H "Accept: application/json"
echo -e "\n\n"

# Test 4: GET non-existent user (should return 404)
echo "4. GET non-existent user (should return 404)"
curl -X GET "$BASE_URL/users/999" -H "Accept: application/json"
echo -e "\n\n"

# Test 5: POST - Create a new user
echo "5. POST - Create a new user"
curl -X POST "$BASE_URL/users" \
  -H "Content-Type: application/json" \
  -d '{
    "firstName": "Alice",
    "lastName": "Williams",
    "email": "alice.williams@company.com",
    "department": "Finance",
    "role": "Financial Analyst",
    "hireDate": "2024-01-15"
  }'
echo -e "\n\n"

# Test 6: POST - Create another user without hireDate
echo "6. POST - Create another user (without hireDate)"
curl -X POST "$BASE_URL/users" \
  -H "Content-Type: application/json" \
  -d '{
    "firstName": "Bob",
    "lastName": "Martinez",
    "email": "bob.martinez@company.com",
    "department": "IT",
    "role": "Network Engineer"
  }'
echo -e "\n\n"

# Test 7: PUT - Update existing user (User 1)
echo "7. PUT - Update existing user (User 1)"
curl -X PUT "$BASE_URL/users/1" \
  -H "Content-Type: application/json" \
  -d '{
    "firstName": "John",
    "lastName": "Doe",
    "email": "john.doe@company.com",
    "department": "IT",
    "role": "Senior Software Engineer",
    "hireDate": "2020-01-15",
    "isActive": true
  }'
echo -e "\n\n"

# Test 8: PUT - Update user and set inactive (User 3)
echo "8. PUT - Update user and set inactive (User 3)"
curl -X PUT "$BASE_URL/users/3" \
  -H "Content-Type: application/json" \
  -d '{
    "firstName": "Mike",
    "lastName": "Johnson",
    "email": "mike.johnson@company.com",
    "department": "IT",
    "role": "System Administrator",
    "hireDate": "2021-06-01",
    "isActive": false
  }'
echo -e "\n\n"

# Test 9: PUT - Attempt to update non-existent user (should return 404)
echo "9. PUT - Attempt to update non-existent user (should return 404)"
curl -X PUT "$BASE_URL/users/999" \
  -H "Content-Type: application/json" \
  -d '{
    "firstName": "Non",
    "lastName": "Existent",
    "email": "non.existent@company.com",
    "department": "IT",
    "role": "Developer",
    "hireDate": "2024-01-01",
    "isActive": true
  }'
echo -e "\n\n"

# Test 10: DELETE - Remove user by ID (User 2)
echo "10. DELETE - Remove user by ID (User 2)"
curl -X DELETE "$BASE_URL/users/2" -w "\nHTTP Status: %{http_code}\n"
echo -e "\n"

# Test 11: DELETE - Attempt to delete non-existent user (should return 404)
echo "11. DELETE - Attempt to delete non-existent user (should return 404)"
curl -X DELETE "$BASE_URL/users/999" -w "\nHTTP Status: %{http_code}\n"
echo -e "\n"

# Test 12: GET - Verify user deletion (User 2 should not exist)
echo "12. GET - Verify user deletion (User 2 should not exist)"
curl -X GET "$BASE_URL/users/2" -H "Accept: application/json"
echo -e "\n\n"

# Test 13: GET all users (final state)
echo "13. GET all users (final state)"
curl -X GET "$BASE_URL/users" -H "Accept: application/json"
echo -e "\n\n"

echo "=========================================="
echo "All tests completed!"
echo "=========================================="
