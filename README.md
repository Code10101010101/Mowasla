Mowasla — Uber-Like Ride-Hailing System

Mowasla is a backend-driven ride-hailing platform inspired by modern mobility services such as Uber and Careem.
The system connects passengers and drivers through real-time ride management, enabling ride requests, tracking, payments, and administrative monitoring.

This project focuses on system architecture design, database modeling, and backend development using C# and SQL.

📌 Project Overview

Mowasla simulates a real-world ride-hailing ecosystem where:

Passengers can request and manage rides.

Drivers receive and respond to ride requests.

Administrators monitor system activity and analytics.

All interactions are handled through a structured relational database and backend logic.

The project emphasizes scalable backend design, entity modeling, and real-time workflow handling.

🛠️ Tech Stack

Backend Language: C#

Database: SQL (Relational Database Design)

Architecture Style: Layered Backend Architecture

Concepts Used:

Object-Oriented Programming (OOP)

Relational Database Modeling

Transaction Management

Role-Based System Design

Real-world Entity Simulation

🧩 System Architecture

The system connects three main roles:

Passenger

Driver

Administrator

Core workflow:

Passenger requests a ride.

Nearby drivers receive ride requests.

Driver accepts/rejects the ride.

Ride status updates in real time.

Payment and ratings are processed after trip completion.

Admin monitors system operations and statistics.

🗄️ Database Design

The database models real-world ride-hailing entities:

Passenger

Driver

Vehicle

Ride

Location

Payment

Rating

Wallet

Transaction

Key database features:

Normalized relational schema

Foreign key relationships

Transaction-safe payment handling

Ride lifecycle tracking

Historical data storage

 Passenger Features

Request rides

Fare estimation before booking

Live driver tracking

Cancel or reschedule rides

View trip history

Rate drivers after ride completion

 Driver Features

Accept or reject incoming ride requests

Update ride status (Arrived → Started → Completed)

Earnings dashboard

Passenger rating system

Ride history tracking

🛡️ Admin Panel Features

User management (Passengers & Drivers)

Monitor ongoing rides

Review system reports

Generate statistics and analytics

Platform activity supervision

🔄 Ride Lifecycle
Ride Requested
      ↓
Driver Matched
      ↓
Driver Accepted
      ↓
Driver Arrived
      ↓
Ride Started
      ↓
Ride Completed
      ↓
Payment Processed + Rating Submitted

🎯 Key Learning Outcomes

This project demonstrates:

Designing large relational database schemas

Translating real-world systems into software models

Backend workflow orchestration

Handling multi-role system interactions

Implementing transactional operations safely

Building scalable service logic
